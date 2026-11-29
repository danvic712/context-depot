export interface PendingTurn {
  readonly sessionId: string;
  readonly leafId: string | null;
  readonly text: string;
  readonly cwd: string;
  started: boolean;
  invalid: boolean;
}
