export interface CapturedTurn {
  readonly clientSessionId: string;
  readonly turnId: string;
  readonly eventId: string;
  readonly messages: readonly [
    { readonly role: "user"; readonly content: string },
    { readonly role: "assistant"; readonly content: string },
  ];
}
