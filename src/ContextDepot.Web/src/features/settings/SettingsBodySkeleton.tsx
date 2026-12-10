import {
  Card,
  CardContent,
  CardFooter,
  CardHeader,
} from "@/components/ui/card";
import {
  Field,
  FieldContent,
  FieldGroup,
  FieldSet,
} from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";

export function SettingsSwitchSkeleton() {
  return (
    <Skeleton
      as="span"
      className="h-[19px] w-8 shrink-0 rounded-full"
      aria-hidden="true"
    />
  );
}

function ToggleRow({
  description,
  border,
}: {
  description?: boolean;
  border?: boolean;
}) {
  return (
    <Field
      orientation="horizontal"
      className={border ? "border-t pt-4" : undefined}
    >
      <FieldContent>
        <Skeleton as="span" className="h-4 w-40 max-w-full" />
        {description && <Skeleton as="span" className="h-4 w-4/5" />}
      </FieldContent>
      <SettingsSwitchSkeleton />
    </Field>
  );
}

/** Reserves the known section geometry without guessing server-dependent row counts. */
export function SettingsBodySkeleton({
  section,
}: {
  section: "inference" | "activity-records" | "telemetry" | "access-keys";
}) {
  switch (section) {
    case "inference":
      return (
        <section aria-hidden="true">
          <section className="settings-inference-routes">
            {["embedding", "chat"].map((capability) => (
              <Card key={capability} className="settings-inference-route">
                <CardHeader className="p-0">
                  <span className="settings-inference-route-heading">
                    <Skeleton as="span" className="h-5 w-24" />
                    <Skeleton as="span" className="h-5 w-16" />
                  </span>
                </CardHeader>
                <CardContent className="grid gap-2 p-0">
                  <Skeleton as="span" className="h-4 w-full" />
                  <Skeleton as="span" className="h-4 w-2/3" />
                </CardContent>
                <CardFooter className="mt-auto p-0">
                  <Skeleton as="span" className="h-8 w-36" />
                </CardFooter>
              </Card>
            ))}
          </section>
          <section className="settings-inference-connections grid gap-3">
            <Skeleton as="span" className="h-4 w-32" />
            <Skeleton as="span" className="h-4 w-3/5" />
          </section>
        </section>
      );
    case "activity-records":
      return (
        <FieldGroup aria-hidden="true" className="gap-4">
          <ToggleRow />
          <ToggleRow description border />
        </FieldGroup>
      );
    case "telemetry":
      return (
        <FieldSet aria-hidden="true">
          <FieldGroup className="gap-4">
            <ToggleRow />
            <FieldSet className="gap-2">
              <Skeleton as="span" className="h-4 w-20" />
              <ToggleRow />
              <ToggleRow />
            </FieldSet>
            <Field>
              <Skeleton as="span" className="h-4 w-24" />
              <Skeleton as="span" className="h-9 w-full" />
              <Skeleton as="span" className="h-4 w-3/4" />
            </Field>
            <FieldSet className="gap-3">
              <Skeleton as="span" className="h-4 w-32" />
              <Skeleton as="span" className="h-4 w-48 max-w-full" />
              <Skeleton as="span" className="h-9 w-40" />
            </FieldSet>
          </FieldGroup>
          <footer className="flex items-center justify-between gap-3 border-t pt-4">
            <Skeleton as="span" className="h-4 w-28" />
            <Skeleton as="span" className="h-9 w-20" />
          </footer>
        </FieldSet>
      );
    case "access-keys":
      return (
        <Card className="settings-key-card" aria-hidden="true">
          <CardHeader className="settings-key-heading p-0">
            <Skeleton as="span" className="settings-key-icon" />
            <Skeleton as="span" className="h-4 w-24" />
            <Skeleton as="span" className="h-5 w-12" />
            <Skeleton as="span" className="settings-key-identifier h-3 w-24" />
          </CardHeader>
          <CardContent className="grid gap-2 p-0">
            <Skeleton as="span" className="h-4 w-28" />
            <Skeleton as="span" className="h-5 w-36" />
          </CardContent>
          <section className="settings-key-dates">
            <Skeleton as="span" className="h-4 w-36" />
            <Skeleton as="span" className="h-4 w-32" />
          </section>
          <CardFooter className="settings-key-actions px-0 pb-0">
            <Skeleton as="span" className="h-9 w-24" />
          </CardFooter>
        </Card>
      );
  }
}
