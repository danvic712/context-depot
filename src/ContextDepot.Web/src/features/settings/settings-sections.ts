import {
  BrainIcon,
  DatabaseIcon,
  InfoIcon,
  KeyRoundIcon,
  LinkIcon,
  ListChecksIcon,
  MonitorIcon,
  RadioTowerIcon,
  SearchIcon,
  SparklesIcon,
} from "lucide-react";

/** The settings anchor order is also the order used by scroll tracking. */
export const settingsSections = [
  ["appearance", "appearance", MonitorIcon],
  ["storage", "storage", DatabaseIcon],
  ["retrieval", "retrieval", SearchIcon],
  ["inference", "settingsInferenceNav", SparklesIcon],
  ["session-memory", "settingsSessionMemoryTitle", BrainIcon],
  ["activity-records", "activityLog", ListChecksIcon],
  ["telemetry", "settingsTelemetryTitle", RadioTowerIcon],
  ["access-keys", "settingsKeysNav", KeyRoundIcon],
  ["connections", "connections", LinkIcon],
  ["about", "about", InfoIcon],
] as const;
