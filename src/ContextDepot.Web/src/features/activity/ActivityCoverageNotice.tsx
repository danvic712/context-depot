import { useTranslation } from "react-i18next";
import type { ActivityCoverage } from "./activity-api";

/** Quiet coverage status for the current query; complete windows need no warning. */
export function ActivityCoverageNotice({
  coverage,
}: {
  coverage: ActivityCoverage;
}) {
  const { t } = useTranslation("activity", { keyPrefix: "coverage" });
  if (coverage.status === "complete") return null;
  const explanation = coverage.reasons.map((reason) => t(reason)).join(" ");
  return (
    <span
      className="activity-coverage-status"
      role="status"
      title={explanation || undefined}
    >
      {t(coverage.status)}
      {explanation && <span className="sr-only"> {explanation}</span>}
    </span>
  );
}
