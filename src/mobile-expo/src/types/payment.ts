export type PaymentMethod = "TARJETA" | "TRANSFERENCIA";

export interface PaymentReceipt {
  id: string;
  receiptNumber: string;
  policyId: string;
  policyNumber: string;
  planName: string;
  holderName: string;
  holderMaskedDocumentId: string;
  amountDop: number;
  currency: string;
  periodYear: number;
  periodMonth: number;
  paymentMethod: PaymentMethod;
  maskedInstrument: string;
  status: string;
  gatewayReference: string;
  idempotencyKey: string;
  paidAt: string;
}

export interface CreatePaymentPayload {
  policyId: string;
  periodYear: number;
  periodMonth: number;
  paymentMethod: PaymentMethod;
  cardLast4?: string;
}
