export type ClaimType = "AUTORIZACION_MEDICA" | "REEMBOLSO";
export type ClaimStatus = "RECIBIDO" | "EN_REVISION" | "OBSERVADO" | "APROBADO" | "RECHAZADO";

export interface ClaimAttachment {
  id: string;
  originalFileName: string;
  contentType: string;
  sizeBytes: number;
  sha256Checksum: string;
  uploadedAt: string;
}

export interface ClaimStatusHistory {
  id: string;
  fromStatus: ClaimStatus | null;
  toStatus: ClaimStatus;
  changedByUserId: string;
  changedByRole: string;
  notes: string | null;
  createdAt: string;
}

export interface ClaimSummary {
  id: string;
  claimNumber: string;
  policyId: string;
  policyNumber: string;
  holderName: string;
  dependentName: string | null;
  type: ClaimType;
  status: ClaimStatus;
  providerName: string;
  requestedAmountDop: number;
  approvedAmountDop: number | null;
  attachmentsCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface ClaimDetail {
  id: string;
  claimNumber: string;
  policyId: string;
  policyNumber: string;
  holderName: string;
  holderMaskedDocumentId: string;
  dependentId: string | null;
  dependentName: string | null;
  type: ClaimType;
  status: ClaimStatus;
  providerName: string;
  procedureSummary: string;
  requestedAmountDop: number;
  approvedAmountDop: number | null;
  reviewerNotes: string | null;
  reviewedByUserId: string | null;
  createdAt: string;
  updatedAt: string;
  reviewedAt: string | null;
  attachments: ClaimAttachment[];
  history: ClaimStatusHistory[];
}

export interface CreateClaimPayload {
  policyId: string;
  dependentId?: string;
  type: ClaimType;
  providerName: string;
  procedureSummary: string;
  requestedAmountDop: number;
}
