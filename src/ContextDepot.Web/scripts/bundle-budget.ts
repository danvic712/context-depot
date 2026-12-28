import { gzipSync } from "node:zlib";
import type { Plugin } from "vite";

// Match Vite's decimal kB. Measure the minified output, not source module estimates.
const limits = { chunk: 500_000, entry: 250_000, initialGzip: 270_000 };
type Chunk = {
  fileName: string;
  isEntry: boolean;
  code: string;
  imports: readonly string[];
  facadeModuleId?: string | null;
  isDynamicEntry?: boolean;
};

// A cold route needs the app shell, its lazy page and one language.
// Other dynamic imports (editors, dialogs, etc.) stay outside this estimate.
function routeRoots(chunks: Chunk[]) {
  const pages = new Map<string, Chunk>();
  const locales = new Map<string, Chunk[]>();
  const loaders: Chunk[] = [];
  for (const chunk of chunks) {
    if (!chunk.isDynamicEntry) continue;
    const id = chunk.facadeModuleId?.replaceAll("\\", "/") ?? "";
    const page = id.match(/\/src\/pages\/[^/]+\/([^/]+)\.tsx$/);
    const locale = id.match(/\/locales\/([^/]+)\/[^/]+\.json$/);
    if (page) pages.set(page[1], chunk);
    if (id.endsWith("/src/lib/translation-loader.ts")) loaders.push(chunk);
    if (locale) {
      const group = locales.get(locale[1]) ?? [];
      group.push(chunk);
      locales.set(locale[1], group);
    }
  }
  return { pages, locales, loaders };
}

/** Enforce entry/static budgets and estimate cold page loads, counting shared files only once. */
export function checkBundleBudget(chunks: Chunk[]) {
  const files = new Map(chunks.map((chunk) => [chunk.fileName, chunk]));
  const compressed = new Map<Chunk, number>();
  function measure(roots: Chunk[]) {
    const visited = new Set(roots);
    let gzip = 0;
    for (const chunk of visited) {
      const size = compressed.get(chunk) ?? gzipSync(chunk.code).byteLength;
      compressed.set(chunk, size);
      gzip += size;
      for (const name of chunk.imports) {
        const dependency = files.get(name);
        if (dependency) visited.add(dependency);
      }
    }
    return { gzip, files: visited.size };
  }

  const { pages, locales, loaders } = routeRoots(chunks);
  const entries = chunks.filter((chunk) => chunk.isEntry);
  if (!entries.length)
    throw new Error("No JavaScript entry found for the bundle budget.");
  const errors: string[] = [];
  const bytes = (chunk: Chunk) => Buffer.byteLength(chunk.code);
  for (const chunk of chunks) {
    const limit = chunk.isEntry ? limits.entry : limits.chunk;
    if (bytes(chunk) > limit)
      errors.push(
        `${chunk.fileName} is ${bytes(chunk)} bytes (limit ${limit})`,
      );
  }

  const reports = entries.map((entry) => {
    const { gzip, files } = measure([entry]);
    if (gzip > limits.initialGzip)
      errors.push(
        `${entry.fileName} static imports including entry total ${gzip} gzip bytes (limit ${limits.initialGzip})`,
      );
    return {
      entry: entry.fileName,
      bytes: bytes(entry),
      gzip,
      files,
      routes: Array.from(pages, ([page, chunk]) => {
        const roots = [entry, chunk, ...loaders];
        const languages = Array.from(locales, ([locale, messages]) => ({
          locale,
          ...measure([...roots, ...messages]),
        }));
        return {
          page,
          ...(languages.sort((a, b) => b.gzip - a.gzip)[0] ?? {
            locale: undefined,
            ...measure(roots),
          }),
        };
      }),
    };
  });
  if (errors.length)
    throw new Error("JavaScript bundle budget exceeded\n" + errors.join("\n"));
  return reports;
}

/** Enforce budgets on the actual production output in local, CI and release builds. */
export function bundleBudget(): Plugin {
  return {
    name: "context-depot-bundle-budget",
    apply: "build",
    generateBundle: {
      order: "post",
      handler(_options, bundle) {
        const chunks = Object.values(bundle).filter(
          (item) => item.type === "chunk",
        );
        for (const report of checkBundleBudget(chunks)) {
          this.info(
            `${report.entry} ${report.bytes} bytes, ${report.files} initial JS files, ${report.gzip} gzip bytes`,
          );
          for (const route of report.routes) {
            this.info(
              `Cold route estimate ${route.page} (${route.locale ?? "no locale"}): ${route.files} JS files, ${route.gzip} gzip bytes`,
            );
          }
        }
      },
    },
  };
}
