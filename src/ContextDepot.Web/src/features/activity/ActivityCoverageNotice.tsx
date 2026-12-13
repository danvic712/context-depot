import { useTranslation } from "react-i18next";
import type { ActivityCoverage } from "./activity-api";

/** Show confirmed gaps independently of the current collection setting. */
export function ActivityCoverageNotice({
  coverage,
}: {
  coverage: ActivityCoverage;
}) {
  const { t } = useTranslation("activity", { keyPrefix: "coverage" });
  const { status, reasons } = coverage;
  if (status === "complete") return null;
  const confirmed = reasons.filter((reason) => reason !== "coverageUnknown");
  if (status === "unknown" && !confirmed.length) return null;

  const explanation = confirmed.map((reason) => t(reason)).join(" ");
  return (
    <span
      className="activity-coverage-status"
      role="status"
      title={explanation || undefined}
    >
      {t(status === "disabled" ? "disabled" : "partial")}
      {explanation && <span className="sr-only"> {explanation}</span>}
    </span>
  );
}
