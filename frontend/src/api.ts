import type {
  AdminAuditLog,
  AdminUser,
  AdminUserDetail,
  Auction,
  AuctionResult,
  AuthConfig,
  AuthSession,
  BidHistoryItem,
  BidResponse,
  BidState,
  Dashboard,
  DashboardAnalytics,
  Eligibility,
  EmailMessageItem,
  ForgotPasswordResult,
  NotificationItem,
  PagedResult,
  PaymentBundle,
  PhoneOtpRequestResult,
  Registration,
  RegistrationResendResult,
  RegistrationStartResult,
  ServiceHealth
} from './types';

const API_BASE = '/api';

type RequestOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  token?: string;
  headers?: Record<string, string>;
  timeoutMs?: number;
};

export class ApiError extends Error {
  status: number;
  payload: unknown;

  constructor(message: string, status: number, payload: unknown) {
    super(message);
    this.status = status;
    this.payload = payload;
  }
}

function randomId(): string {
  return typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : `req-${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

function extractMessage(data: unknown): string {
  if (typeof data === 'string') return data;
  if (data && typeof data === 'object') {
    const value = data as Record<string, unknown>;
    return String(value.message ?? value.title ?? value.code ?? 'Yêu cầu không thành công.');
  }
  return 'Yêu cầu không thành công.';
}

async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const headers: Record<string, string> = {
    'X-Correlation-Id': randomId(),
    ...(options.headers ?? {})
  };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (options.token) headers.Authorization = `Bearer ${options.token}`;

  const controller = new AbortController();
  const timeout = window.setTimeout(() => controller.abort(), options.timeoutMs ?? 15_000);

  try {
    const response = await fetch(`${API_BASE}${path}`, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: controller.signal
    });

    const text = await response.text();
    let payload: unknown = null;
    try { payload = text ? JSON.parse(text) : null; } catch { payload = text; }
    if (!response.ok) throw new ApiError(extractMessage(payload), response.status, payload);
    return payload as T;
  } catch (error) {
    if (error && typeof error === 'object' && 'name' in error && error.name === 'AbortError') {
      throw new Error('Dịch vụ phản hồi quá lâu. Hãy kiểm tra Gateway hoặc thử lại.');
    }
    throw error;
  } finally {
    window.clearTimeout(timeout);
  }
}

export const api = {
  login(email: string, password: string) {
    return request<AuthSession>('/auth/login', { method: 'POST', body: { email, password } });
  },

  register(fullName: string, email: string, password: string) {
    return request<AuthSession>('/auth/register', { method: 'POST', body: { fullName, email, password } });
  },

  startRegistration(payload: { fullName: string; email: string; phoneNumber: string; password: string; acceptedTerms: boolean; phoneProvider: 'Firebase' | 'Server' }) {
    return request<RegistrationStartResult>('/auth/registration/start', { method: 'POST', body: payload });
  },

  verifyRegistration(payload: { registrationId: string; emailCode: string; phoneCode?: string; firebasePhoneIdToken?: string }) {
    return request<AuthSession>('/auth/registration/verify', { method: 'POST', body: payload });
  },

  resendRegistrationOtp(registrationId: string, channel: 'email' | 'phone') {
    return request<RegistrationResendResult>(`/auth/registration/${registrationId}/resend`, { method: 'POST', body: { channel } });
  },

  forgotPassword(email: string) {
    return request<ForgotPasswordResult>('/auth/password/forgot', { method: 'POST', body: { email } });
  },

  resetPassword(challengeId: string, code: string, newPassword: string) {
    return request<{ reset: boolean; message: string }>('/auth/password/reset', { method: 'POST', body: { challengeId, code, newPassword } });
  },

  getAuthConfig() { return request<AuthConfig>('/auth/config', { timeoutMs: 5_000 }); },
  exchangeFirebaseToken(idToken: string, fullName?: string, email?: string) {
    return request<AuthSession>('/auth/firebase', { method: 'POST', body: { idToken, fullName, email } });
  },
  loginWithGoogle(credential: string) {
    return request<AuthSession>('/auth/google', { method: 'POST', body: { credential } });
  },
  requestPhoneOtp(phoneNumber: string) {
    return request<PhoneOtpRequestResult>('/auth/phone/request-otp', { method: 'POST', body: { phoneNumber } });
  },
  verifyPhoneOtp(phoneNumber: string, code: string, fullName?: string, email?: string) {
    return request<AuthSession>('/auth/phone/verify-otp', { method: 'POST', body: { phoneNumber, code, fullName, email } });
  },
  getMe(token: string) {
    return request<Omit<AuthSession, 'accessToken'>>('/auth/me', { token });
  },

  listAdminUsers(token: string, params?: { search?: string; role?: string; status?: string }) {
    const query = new URLSearchParams();
    if (params?.search) query.set('search', params.search);
    if (params?.role && params.role !== 'All') query.set('role', params.role);
    if (params?.status && params.status !== 'All') query.set('status', params.status);
    return request<AdminUser[]>(`/auth/admin/users${query.size ? `?${query.toString()}` : ''}`, { token });
  },
  getAdminUser(token: string, userId: string) {
    return request<AdminUserDetail>(`/auth/admin/users/${userId}`, { token });
  },
  updateAdminUser(token: string, userId: string, payload: { role?: string; isActive?: boolean; reason?: string }) {
    return request<AdminUser>(`/auth/admin/users/${userId}`, { method: 'PATCH', token, body: payload });
  },
  revokeUserSessions(token: string, userId: string, reason?: string) {
    return request<{ revoked: boolean }>(`/auth/admin/users/${userId}/revoke-sessions`, { method: 'POST', token, body: { reason } });
  },
  unlockUserLogin(token: string, userId: string, reason?: string) {
    return request<AdminUser>(`/auth/admin/users/${userId}/unlock-login`, { method: 'POST', token, body: { reason } });
  },
  getAuditLogs(token: string, params?: { page?: number; pageSize?: number; search?: string; action?: string }) {
    const query = new URLSearchParams();
    query.set('page', String(params?.page ?? 1));
    query.set('pageSize', String(params?.pageSize ?? 25));
    if (params?.search) query.set('search', params.search);
    if (params?.action && params.action !== 'All') query.set('action', params.action);
    return request<PagedResult<AdminAuditLog>>(`/auth/admin/audit-logs?${query.toString()}`, { token });
  },

  listAuctions(params?: { status?: string; search?: string }) {
    const query = new URLSearchParams();
    if (params?.status) query.set('status', params.status);
    if (params?.search) query.set('search', params.search);
    return request<Auction[]>(`/auctions${query.size ? `?${query.toString()}` : ''}`);
  },
  getAuction(auctionId: string) { return request<Auction>(`/auctions/${auctionId}`); },
  getResult(auctionId: string) { return request<AuctionResult>(`/auctions/${auctionId}/result`); },
  createAuction(token: string, payload: Record<string, unknown>) {
    return request<Auction>('/auctions', { method: 'POST', token, body: payload });
  },
  updateAuction(token: string, auctionId: string, payload: Record<string, unknown>) {
    return request<Auction>(`/auctions/${auctionId}`, { method: 'PUT', token, body: payload });
  },
  publishAuction(token: string, auctionId: string) { return request<Auction>(`/auctions/${auctionId}/publish`, { method: 'POST', token }); },
  openAuction(token: string, auctionId: string) { return request<Auction>(`/auctions/${auctionId}/open`, { method: 'POST', token }); },
  closeAuction(token: string, auctionId: string) { return request<{ auctionId: string; status: string }>(`/auctions/${auctionId}/close`, { method: 'POST', token }); },
  cancelAuction(token: string, auctionId: string) { return request<Auction>(`/auctions/${auctionId}/cancel`, { method: 'POST', token }); },
  registerAuction(token: string, auctionId: string) { return request<Registration>(`/auctions/${auctionId}/registrations`, { method: 'POST', token }); },
  getRegistration(token: string, auctionId: string) { return request<Registration>(`/auctions/${auctionId}/registrations/me`, { token }); },
  getRegistrations(token: string, auctionId: string) { return request<Registration[]>(`/auctions/${auctionId}/registrations`, { token }); },

  getBidState(auctionId: string) { return request<BidState>(`/bids/auctions/${auctionId}/state`); },
  getBidHistory(auctionId: string, take = 30) { return request<BidHistoryItem[]>(`/bids/auctions/${auctionId}/history?take=${take}`); },
  getMyBids(token: string, auctionId: string) { return request<BidHistoryItem[]>(`/bids/auctions/${auctionId}/my-bids`, { token }); },
  getEligibility(token: string, auctionId: string) { return request<Eligibility>(`/bids/auctions/${auctionId}/eligibility`, { token }); },
  placeBid(token: string, auctionId: string, bidAmount: number) {
    return request<BidResponse>('/bids', { method: 'POST', token, headers: { 'X-Idempotency-Key': randomId() }, body: { auctionId, bidAmount } });
  },

  async confirmDeposit(token: string, auctionId: string) {
    let lastError: unknown;
    for (let attempt = 0; attempt < 10; attempt += 1) {
      try { return await request(`/payments/deposits/${auctionId}/confirm`, { method: 'POST', token }); }
      catch (error) {
        lastError = error;
        if (!(error instanceof ApiError) || error.status !== 404 || attempt === 9) throw error;
        await new Promise((resolve) => window.setTimeout(resolve, 600));
      }
    }
    throw lastError;
  },
  getPayments(token: string) { return request<PaymentBundle>('/payments/me', { token }); },
  confirmSettlement(token: string, settlementId: string) { return request(`/payments/settlements/${settlementId}/confirm`, { method: 'POST', token }); },
  getAdminPayments(token: string) { return request<PaymentBundle>('/payments/admin', { token }); },
  confirmRefund(token: string, refundId: string) { return request(`/payments/refunds/${refundId}/confirm`, { method: 'POST', token }); },

  getNotifications(token: string) { return request<NotificationItem[]>('/notifications/me', { token }); },
  markNotificationRead(token: string, notificationId: string) { return request<NotificationItem>(`/notifications/${notificationId}/read`, { method: 'POST', token }); },
  getAdminEmails(token: string) { return request<EmailMessageItem[]>('/notifications/admin/emails', { token }); },

  getDashboard() { return request<Dashboard>('/reports/dashboard'); },
  getDashboardAnalytics(days = 14) { return request<DashboardAnalytics>(`/reports/dashboard/analytics?days=${days}`); },

  async getSystemHealth(): Promise<ServiceHealth[]> {
    const services = [
      ['auth', 'Auth Service'],
      ['auction', 'Auction Service'],
      ['bidding', 'Bidding Service'],
      ['payment', 'Payment Service'],
      ['notification', 'Notification Service'],
      ['report', 'Report Service']
    ] as const;
    return Promise.all(services.map(async ([key, name]) => {
      const started = performance.now();
      try {
        const response = await fetch(`${API_BASE}/health/${key}`, { cache: 'no-store' });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        return { key, name, ok: true, latencyMs: Math.round(performance.now() - started), checkedAt: new Date().toISOString() };
      } catch (error) {
        return { key, name, ok: false, latencyMs: Math.round(performance.now() - started), checkedAt: new Date().toISOString(), error: friendlyError(error) };
      }
    }));
  }
};

export function friendlyError(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof Error) return error.message;
  return 'Đã xảy ra lỗi. Vui lòng thử lại.';
}
