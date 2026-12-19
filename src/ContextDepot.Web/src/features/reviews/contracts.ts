/** ReviewBatch management payload. */
export interface ReviewBatch {
  examined: number;
  created: number;
  existing: number;
  truncated: boolean;
  nextCursor?: string | null;
}
/** ReviewCandidate management payload. */
export interface ReviewCandidate {
  index: number;
  summary: string;
  key: string;
  kind: string;
  fragments: string[];
}
/** ReviewCommand management payload. */
export interface ReviewCommand {
  version: number;
  action: string;
  targetId?: string | null;
  content?: string | null;
  days?: number | null;
  coexistenceConfirmed: boolean;
  targetConfirmed: boolean;
  targetToken?: string | null;
  requestId?: string | null;
  previewToken?: string | null;
}
/** ReviewCount management payload. */
export interface ReviewCount {
  workspaceId: string;
  openCount: number;
}
/** ReviewDetail management payload. */
export interface ReviewDetail {
  timeoutChange?: string;
  issue: ReviewRow;
  reason: string;
  targets: ReviewRecord[];
  evidence: ReviewEvidence;
  allowedActions: ReviewOption[];
  history: ReviewResult[];
  comparisonStatus: string;
  requiresTargetConfirmation: boolean;
  conflictOrigin?: string | null;
  obsoleteReason?: string | null;
  targetToken?: string | null;
  serverNow: string;
  accessValidUntil?: string | null;
}
/** ReviewEvidence management payload. */
export interface ReviewEvidence {
  state: string;
  candidates: ReviewCandidate[];
  expiresAt?: string | null;
}
/** ReviewFilter management payload. */
export interface ReviewFilter {
  workspaceId?: string | null;
  contextId?: string | null;
  status?: string | null;
  kind?: string | null;
  priority?: string | null;
  cursor?: string | null;
  limit: number;
  includePreview: boolean;
  q?: string | null;
  source?: string | null;
  createdDays?: number | null;
  expiry?: string | null;
  targets?: string | null;
}
/** ReviewOption management payload. */
export interface ReviewOption {
  name: string;
  enabled: boolean;
  reason?: string | null;
}
/** ReviewPage management payload. */
export interface ReviewPage {
  items: ReviewRow[];
  nextCursor?: string | null;
}
/** ReviewPreview management payload. */
export interface ReviewPreview {
  previewToken: string;
  expiresAt: string;
  before?: string | null;
  after?: string | null;
  retained: string[];
  retrievalImpact: string;
  status: string;
  remindAt?: string | null;
  serverNow: string;
  accessValidUntil?: string | null;
}
/** ReviewRecord management payload. */
export interface ReviewRecord {
  id: string;
  title?: string | null;
  content: string;
  kind: string;
  key?: string | null;
  validFrom?: string | null;
  validUntil?: string | null;
  expiresAt?: string | null;
  status: string;
  retrievalEligible: boolean;
  matchReason: string;
}
/** ReviewReport management payload. */
export interface ReviewReport {
  contextId: string;
  kind: string;
  relatedContextId?: string | null;
}
/** ReviewReported management payload. */
export interface ReviewReported {
  id: string;
  status: string;
  created: boolean;
}
/** ReviewResult management payload. */
export interface ReviewResult {
  requestId: string;
  id: string;
  status: string;
  version: number;
  action: string;
  actedAt: string;
  targetId?: string | null;
  resultContextId?: string | null;
  remindAt?: string | null;
}
/** ReviewRow management payload. */
export interface ReviewRow {
  id: string;
  version: number;
  workspaceId: string;
  workspaceName: string;
  displayTitle: string;
  targetCount: number;
  kind: string;
  priority: string;
  status: string;
  source: string;
  createdAt: string;
  remindAt?: string | null;
  evidenceExpiresAt?: string | null;
}
/** ReviewScan management payload. */
export interface ReviewScan {
  workspaceId: string;
  cursor?: string | null;
}
/** ReviewSummary management payload. */
export interface ReviewSummary {
  openCount: number;
  highPriorityCount: number;
  expiringWithin24hCount: number;
  previewItems: ReviewRow[];
  workspaces: ReviewCount[];
}
