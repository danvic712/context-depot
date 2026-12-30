export interface CaptureConnection {
  readonly mcpServer: string;
  readonly endpoint: string;
  /** User-confirmed, connection-specific binding. Local checkout paths stay on the host. */
  readonly project?: { readonly workspace: string; readonly expectedWorkspaceId: string };
  /** Local signing configuration, never included in tool arguments. */
  readonly host?: { id: string; secret: string; project: string; directory: string; approvalFile: string };
  readonly headers: Headers;
}
