import { useState } from "react";
import { useTranslation } from "react-i18next";
import { AppSelect } from "@/components/ui/AppSelect";
import { Button } from "@/components/ui/button";
import { useRequestResource } from "@/hooks/use-request-resource";
import { getAccessKeys } from "@/features/settings/settings-api";

const allOption = ":all:";

/** Map management keys to display names without exposing key values. */
async function loadKeyOptions(signal: AbortSignal) {
  const { items } = await getAccessKeys(signal);
  return items.map(({ id, name }) => ({ value: id, label: name }));
}

/** Keep a historical selection visible and retry only the key lookup, outside the filter row. */
export function useActivityKeyFilter(
  accessKeyId: string | undefined,
  onChange: (value: string | undefined) => void,
) {
  const { t } = useTranslation("activity");
  const { t: common } = useTranslation();
  const [keyAttempt, setKeyAttempt] = useState(0);
  const keys = useRequestResource(
    "activity-access-keys",
    keyAttempt,
    loadKeyOptions,
  );
  const keyOptions = [
    { value: allOption, label: t("calls.allKeys") },
    ...(keys.data ?? []),
  ];
  const selectedKey = keyOptions.find(
    ({ value }) => value.toLowerCase() === accessKeyId?.toLowerCase(),
  );
  if (accessKeyId && !selectedKey) {
    keyOptions.push({
      value: accessKeyId,
      label: keys.pending ? t("calls.selectedKey") : t("calls.historicalKey"),
    });
  }

  return {
    control: (
      <AppSelect
        contentPosition="popper"
        contentAlign="start"
        label={t("calls.accessKey")}
        value={selectedKey?.value ?? accessKeyId ?? allOption}
        className="activity-filter-control sm:max-w-40"
        options={keyOptions}
        onChange={(value) => onChange(value === allOption ? undefined : value)}
      />
    ),
    error: keys.error && (
      <span className="activity-key-error" role="status">
        {t("calls.keysError")}
        <Button
          type="button"
          variant="link"
          onClick={() => setKeyAttempt((attempt) => attempt + 1)}
        >
          {common("retry")}
        </Button>
      </span>
    ),
  };
}
