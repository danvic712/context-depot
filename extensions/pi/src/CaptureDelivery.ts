export type CaptureDelivery =
  | { readonly outcome: "accepted" | "skipped"; readonly receiptId: string; readonly turnReceiptId?: string; readonly suggestion?: {id:string; path:string; confirmations:number} }
  | { readonly outcome: "unavailable" | "rejected" | "unknown" | "cancelled" | "busy" };
