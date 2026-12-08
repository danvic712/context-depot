#!/usr/bin/env bash
set -euo pipefail

extension_dir=$(cd -- "$(dirname -- "$0")/.." && pwd)
repository_dir=$(cd -- "$extension_dir/../.." && pwd)
output_dir=${1:?Pass the npm archive output directory}
mkdir -p -- "$output_dir"
output_dir=$(cd -- "$output_dir" && pwd)

stage=$(mktemp -d)
trap 'rm -rf -- "$stage"' EXIT
cp -R -- "$extension_dir/src" "$stage/"
cp -- "$extension_dir/package.json" "$extension_dir/README.md" "$repository_dir/LICENSE" "$stage/"
mkdir -p -- "$stage/skills/context-depot"
cp -- "$repository_dir/skills/context-depot/SKILL.md" "$stage/skills/context-depot/"

# Check the actual npm file list before returning the archive for publication.
(cd -- "$stage" && npm pack --ignore-scripts --json > "$stage/pack.json")
archive=$(node --input-type=module - "$stage/pack.json" "$stage/package.json" <<'NODE'
import { readFileSync, readdirSync } from 'node:fs';
import { dirname } from 'node:path';

const [packPath, manifestPath] = process.argv.slice(2);
const packed = JSON.parse(readFileSync(packPath, 'utf8'));
const archives = Array.isArray(packed) ? packed : Object.values(packed);
if (archives.length !== 1) throw new Error('Expected one npm pack archive');
const [archive] = archives;
const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
const files = new Set(archive.files.map(({ path }) => path));
const entries = [
  ...manifest.pi.extensions,
  manifest.thinkrail.server,
  ...Object.values(manifest.exports),
].map(path => path.replace(/^\.\//, ''));
const expected = new Set([
  'package.json', 'README.md', 'LICENSE', 'skills/context-depot/SKILL.md',
  ...entries,
  ...readdirSync(dirname(manifestPath) + '/src', { recursive: true })
    .filter(path => path.endsWith('.ts'))
    .map(path => 'src/' + path),
]);

for (const path of expected) {
  if (!files.has(path)) throw new Error(`Missing npm package file: ${path}`);
}
for (const path of files) {
  if (!expected.has(path)) throw new Error(`Unexpected npm package file: ${path}`);
}
process.stdout.write(archive.filename);
NODE
)
mv -- "$stage/$archive" "$output_dir/$archive"
printf '%s\n' "$output_dir/$archive"
