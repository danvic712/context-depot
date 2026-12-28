import { MonitorIcon, MoonIcon, SunIcon } from "lucide-react";

export const themeOptions = [
  { value: "light", Icon: SunIcon },
  { value: "dark", Icon: MoonIcon },
  { value: "system", Icon: MonitorIcon },
] as const;
