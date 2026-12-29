export interface PlanSummary {
  id: string;
  code: string;
  name: string;
  coverageType: string;
  monthlyPremiumDop: number;
  annualCoverageLimitDop: number;
  copayPercent: number;
  maxDependents: number;
  description: string;
}

export interface Dependent {
  id: string;
  fullName: string;
  maskedDocumentId: string | null;
  relationship: string;
  birthDate: string;
  memberCardCode: string;
  isActive: boolean;
  createdAt: string;
}

export interface PolicySummary {
  id: string;
  policyNumber: string;
  memberCardCode: string;
  holderName: string;
  status: string;
  planName: string;
  planCode: string;
  coverageType: string;
  monthlyPremiumDop: number;
  annualCoverageLimitDop: number;
  copayPercent: number;
  activeDependentsCount: number;
  maxDependents: number;
  startDate: string;
  endDate: string;
}

export interface PolicyDetail {
  id: string;
  policyNumber: string;
  memberCardCode: string;
  holderName: string;
  holderMaskedDocumentId: string;
  status: string;
  plan: PlanSummary;
  startDate: string;
  endDate: string;
  dependents: Dependent[];
}

export interface AddDependentPayload {
  fullName: string;
  documentId?: string;
  relationship: "CONYUGE" | "HIJO" | "PADRE" | "MADRE";
  birthDate: string; // YYYY-MM-DD
}

export interface DigitalCard {
  policyId: string;
  policyNumber: string;
  memberCardCode: string;
  holderName: string;
  holderMaskedDocumentId: string;
  planName: string;
  coverageType: string;
  copayPercent: number;
  status: string;
  policyEndDate: string;
  coveredDependentNames: string[];
  qrPayload: string;
  verificationCode: string;
  issuedAt: string;
  offlineValidUntil: string;
}
