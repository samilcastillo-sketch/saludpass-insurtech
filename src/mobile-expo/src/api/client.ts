import {
  AnalystOverview,
  AuthResponse,
  LoginPayload,
  ProblemDetails,
  RegisterPayload,
  UserProfile,
} from "../types/auth";
import {
  AddDependentPayload,
  Dependent,
  DigitalCard,
  PolicyDetail,
  PolicySummary,
} from "../types/policy";
import { ClaimDetail, ClaimSummary, CreateClaimPayload } from "../types/claim";
import { CreatePaymentPayload, PaymentReceipt } from "../types/payment";
import { tokenStorage } from "../services/tokenStorage";

const API_BASE_URL =
  process.env.EXPO_PUBLIC_API_URL ?? "http://localhost:5080/api/v1";

export class ApiError extends Error {
  status: number;
  errorCode: string;
  correlationId?: string;

  constructor(status: number, message: string, errorCode = "API_ERROR", correlationId?: string) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.errorCode = errorCode;
    this.correlationId = correlationId;
  }
}

function generateCorrelationId(): string {
  return `mob-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

let inFlightRefresh: Promise<boolean> | null = null;

async function tryRefreshSession(): Promise<boolean> {
  if (inFlightRefresh) return inFlightRefresh;

  inFlightRefresh = (async () => {
    const refreshToken = await tokenStorage.getRefreshToken();
    if (!refreshToken) return false;

    const response = await fetch(`${API_BASE_URL}/auth/refresh`, {
      method: "POST",
      headers: {
        "Content-Type": "application/json",
        "X-Correlation-Id": generateCorrelationId(),
      },
      body: JSON.stringify({ refreshToken }),
    });

    if (!response.ok) {
      await tokenStorage.clearTokens();
      return false;
    }

    const data: AuthResponse = await response.json();
    await tokenStorage.saveTokens(data.accessToken, data.refreshToken);
    return true;
  })().finally(() => {
    inFlightRefresh = null;
  });

  return inFlightRefresh;
}

async function request<T>(
  path: string,
  options: RequestInit = {},
  authenticated = false,
  retried = false
): Promise<T> {
  const headers: Record<string, string> = {
    "Content-Type": "application/json",
    "X-Correlation-Id": generateCorrelationId(),
    ...(options.headers as Record<string, string> | undefined),
  };

  if (authenticated) {
    const accessToken = await tokenStorage.getAccessToken();
    if (accessToken) {
      headers.Authorization = `Bearer ${accessToken}`;
    }
  }

  const response = await fetch(`${API_BASE_URL}${path}`, {
    ...options,
    headers,
  });

  // Reintenta automáticamente una vez rotando el Refresh Token si expiró el Access Token.
  if (authenticated && response.status === 401 && !retried) {
    const refreshed = await tryRefreshSession();
    if (refreshed) {
      return request<T>(path, options, true, true);
    }
  }

  if (response.status === 204) {
    return undefined as T;
  }

  if (!response.ok) {
    let problem: ProblemDetails = {};
    try {
      problem = await response.json();
    } catch {
      // Sin cuerpo JSON
    }
    throw new ApiError(
      response.status,
      problem.detail ?? `Error HTTP ${response.status}`,
      problem.errorCode ?? problem.title ?? "HTTP_ERROR",
      problem.correlationId ?? response.headers.get("X-Correlation-Id") ?? undefined
    );
  }

  return response.json() as Promise<T>;
}

export const saludPassApi = {
  register(payload: RegisterPayload): Promise<AuthResponse> {
    return request<AuthResponse>("/auth/register", {
      method: "POST",
      body: JSON.stringify(payload),
    });
  },

  login(payload: LoginPayload): Promise<AuthResponse> {
    return request<AuthResponse>("/auth/login", {
      method: "POST",
      body: JSON.stringify(payload),
    });
  },

  logout(refreshToken: string): Promise<void> {
    return request<void>("/auth/logout", {
      method: "POST",
      body: JSON.stringify({ refreshToken }),
    });
  },

  getMe(): Promise<UserProfile> {
    return request<UserProfile>("/auth/me", { method: "GET" }, true);
  },

  getBackofficeOverview(): Promise<AnalystOverview> {
    return request<AnalystOverview>("/backoffice/overview", { method: "GET" }, true);
  },

  getMyPolicies(): Promise<PolicySummary[]> {
    return request<PolicySummary[]>("/policies/my", { method: "GET" }, true);
  },

  getPolicyDetail(policyId: string): Promise<PolicyDetail> {
    return request<PolicyDetail>(`/policies/${policyId}`, { method: "GET" }, true);
  },

  addDependent(policyId: string, payload: AddDependentPayload): Promise<Dependent> {
    return request<Dependent>(
      `/policies/${policyId}/dependents`,
      { method: "POST", body: JSON.stringify(payload) },
      true
    );
  },

  removeDependent(policyId: string, dependentId: string): Promise<void> {
    return request<void>(
      `/policies/${policyId}/dependents/${dependentId}`,
      { method: "DELETE" },
      true
    );
  },

  getDigitalCard(policyId: string): Promise<DigitalCard> {
    return request<DigitalCard>(`/policies/${policyId}/digital-card`, { method: "GET" }, true);
  },

  getMyClaims(): Promise<ClaimSummary[]> {
    return request<ClaimSummary[]>("/claims/my", { method: "GET" }, true);
  },

  getClaimDetail(claimId: string): Promise<ClaimDetail> {
    return request<ClaimDetail>(`/claims/${claimId}`, { method: "GET" }, true);
  },

  createClaim(payload: CreateClaimPayload): Promise<ClaimDetail> {
    return request<ClaimDetail>(
      "/claims",
      { method: "POST", body: JSON.stringify(payload) },
      true
    );
  },

  resubmitClaim(claimId: string, notes?: string): Promise<ClaimDetail> {
    return request<ClaimDetail>(
      `/claims/${claimId}/resubmit`,
      { method: "POST", body: JSON.stringify({ notes }) },
      true
    );
  },

  getMyPayments(): Promise<PaymentReceipt[]> {
    return request<PaymentReceipt[]>("/payments/my", { method: "GET" }, true);
  },

  createPayment(payload: CreatePaymentPayload, idempotencyKey: string): Promise<PaymentReceipt> {
    return request<PaymentReceipt>(
      "/payments",
      {
        method: "POST",
        headers: { "Idempotency-Key": idempotencyKey },
        body: JSON.stringify(payload),
      },
      true
    );
  },

  getReceiptPdfUrl(paymentId: string): string {
    return `${API_BASE_URL}/payments/${paymentId}/receipt.pdf`;
  },
};
