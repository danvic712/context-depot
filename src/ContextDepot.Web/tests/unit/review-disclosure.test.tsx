import { expect, test } from "bun:test";
import { renderToStaticMarkup } from "react-dom/server";
import { ReviewDisclosure } from "../../src/features/reviews/ReviewDisclosure";
import { Difference } from "../../src/features/reviews/Difference";
import type { ReviewRow } from "../../src/features/reviews/contracts";

test("only the expanded issue renders its inline evidence", () => {
  const row: ReviewRow = {
    id: "a",
    workspaceId: "s",
    workspaceName: "Orders",
    displayTitle: "Timeout",
    version: 1,
    kind: "conflict",
    source: "capture",
    status: "open",
    priority: "high",
    targetCount: 1,
    createdAt: "2026-12-13T00:00:00Z",
  };
  const html = renderToStaticMarkup(
    <>
      {["a", "b"].map((id) => (
        <ReviewDisclosure
          key={id}
          row={{ ...row, id }}
          open={id === "a"}
          onOpenChange={() => {}}
        >
          <p>evidence-{id}</p>
        </ReviewDisclosure>
      ))}
    </>,
  );
  expect(html.match(/aria-expanded="true"/g)).toHaveLength(1);
  expect(html.match(/aria-expanded="false"/g)).toHaveLength(1);
  expect(html).toContain("evidence-a");
  expect(html).not.toContain("evidence-b");
});
test("comparison highlights the entire changed number on either side", () => {
  for (const [before, after] of [
    ["30", "60"],
    ["60", "30"],
    ["1.25", "1.29"],
  ] as const) {
    const html = renderToStaticMarkup(
      <Difference text={`⏱ ${before} 秒`} other={`⏱ ${after} 秒`} />,
    );
    expect(html).toBe(`⏱ <mark>${before}</mark> 秒`);
  }
});
