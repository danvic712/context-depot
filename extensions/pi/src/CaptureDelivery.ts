export type CaptureDelivery =
  | { readonly outcome: "accepted" | "skipped"; readonly receiptId: string; readonly turnReceiptId: string }
  | { readonly outcome: "unavailable" | "rejected" | "unknown" | "cancelled" | "busy" };
