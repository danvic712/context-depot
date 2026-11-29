import type { CaptureConnection } from "./CaptureConnection.ts";

export interface CaptureHostConfiguration extends CaptureConnection {
  readonly projectRoots?: readonly string[];
  readonly allowAllProjects: boolean;
}
