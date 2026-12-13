/** Highlight the changed range without splitting numbers or Unicode code points. */
export function Difference({
  text,
  other,
}: {
  text: string;
  other?: string | null;
}) {
  if (!other || text === other) return text;
  const tokens = (value: string) =>
    value.match(/\p{Decimal_Number}+(?:\.\p{Decimal_Number}+)?|./gsu) ?? [];
  const a = tokens(text),
    b = tokens(other);
  let start = 0,
    end = 0;
  while (start < a.length && a[start] === b[start]) start++;
  while (
    end < Math.min(a.length, b.length) - start &&
    a[a.length - 1 - end] === b[b.length - 1 - end]
  )
    end++;
  return (
    <>
      {a.slice(0, start).join("")}
      {start < a.length - end && (
        <mark>{a.slice(start, a.length - end).join("")}</mark>
      )}
      {a.slice(a.length - end).join("")}
    </>
  );
}
