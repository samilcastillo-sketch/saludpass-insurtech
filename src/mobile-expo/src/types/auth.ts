export type UserRole = "AFILIADO" | "ANALISTA" | "AUDITOR";

export interface UserProfile {
  id: string;
  fullName: string;
  email: string;
  maskedDocumentId: string;
  role: UserRole;
  isActive: boolean;
  createdAt: string;
  lastLoginAt: string | null;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  tokenType: string;
  expiresInSeconds: number;
  user: UserProfile;
}

export interface RegisterPayload {
  fullName: string;
  email: string;
  documentId: string;
  password: string;
}

export interface LoginPayload {
  email: string;
  password: string;
}

export interface AnalystOverview {
  totalAffiliates: number;
  activeUsers: number;
  totalPolicies: number;
  activeDependents: number;
  recentAuditEvents: number;
  message: string;
}

export interface ProblemDetails {
  status?: number;
  title?: string;
  detail?: string;
  errorCode?: string;
  correlationId?: string;
}
