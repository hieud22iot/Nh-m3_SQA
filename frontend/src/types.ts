export type Role = 'Bidder' | 'Admin';
export type Tone = 'success' | 'error' | 'info' | 'warning';

export interface AuthSession {
  userId: string;
  fullName: string;
  email?: string | null;
  phoneNumber?: string | null;
  role: Role;
  emailVerified?: boolean;
  phoneVerified?: boolean;
  authMethod?: string;
  accessToken: string;
}

export interface AdminUser {
  userId: string;
  fullName: string;
  email?: string | null;
  phoneNumber?: string | null;
  role: Role;
  createdMethod: string;
  emailVerified: boolean;
  phoneVerified: boolean;
  isActive: boolean;
  createdAt: string;
  lastLoginAt?: string | null;
  lockedUntil?: string | null;
  failedLoginCount?: number;
  passwordChangedAt?: string | null;
}

export interface AdminUserDetail {
  user: AdminUser;
  auditLogs: AdminAuditLog[];
}

export interface AdminAuditLog {
  adminAuditLogId: string;
  actorUserId?: string | null;
  actorName: string;
  action: string;
  targetType: string;
  targetId?: string | null;
  targetName?: string | null;
  reason?: string | null;
  detailsJson?: string | null;
  ipAddress?: string | null;
  correlationId?: string | null;
  success: boolean;
  createdAt: string;
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface FirebaseWebConfig {
  apiKey: string;
  authDomain: string;
  projectId: string;
  appId: string;
  messagingSenderId?: string;
  storageBucket?: string;
}

export interface FirebaseRuntimeConfig {
  enabled: boolean;
  googleEnabled: boolean;
  phoneEnabled: boolean;
  useEmulator: boolean;
  emulatorUrl: string;
  webConfig?: FirebaseWebConfig | null;
}

export interface AuthConfig {
  firebase: FirebaseRuntimeConfig;
  googleEnabled: boolean;
  googleClientId: string;
  phoneOtpEnabled: boolean;
  phoneOtpMode: 'Mock' | 'Twilio' | string;
  demoOtpVisible: boolean;
}

export interface PhoneOtpRequestResult {
  sent: boolean;
  mode: string;
  expiresInSeconds: number;
  demoCode?: string | null;
}

export interface RegistrationStartResult {
  registrationId: string;
  expiresInSeconds: number;
  resendCooldownSeconds: number;
  emailMasked: string;
  phoneMasked: string;
  phoneProvider: 'Firebase' | 'Server' | string;
  demoEmailCode?: string | null;
  demoPhoneCode?: string | null;
}

export interface RegistrationResendResult {
  sent: boolean;
  channel?: string;
  expiresInSeconds?: number;
  demoCode?: string | null;
  clientActionRequired?: boolean;
  message?: string;
}

export interface ForgotPasswordResult {
  accepted: boolean;
  challengeId?: string;
  emailMasked?: string;
  expiresInSeconds?: number;
  demoCode?: string | null;
  message?: string;
}

export interface Auction {
  auctionId: string;
  plateNumber: string;
  provinceCode: string;
  vehicleType: string;
  description: string;
  registrationStartTime: string;
  registrationEndTime: string;
  startTime: string;
  originalEndTime: string;
  currentEndTime: string;
  endTime: string;
  startingPrice: number;
  stepPrice: number;
  depositAmount: number;
  extensionThresholdSeconds: number;
  extensionDurationSeconds: number;
  extensionCount: number;
  status: string;
  participantCount: number;
  winningAmount?: number | null;
  closedAt?: string | null;
  createdAt?: string;
  updatedAt?: string | null;
}

export interface BidState {
  auctionId: string;
  status: string;
  startTime: string;
  originalEndTime: string;
  currentEndTime: string;
  endTime: string;
  startingPrice: number;
  stepPrice: number;
  currentHighestBid?: number | null;
  lastBidTime?: string | null;
  extensionCount: number;
  extensionThresholdSeconds: number;
  extensionDurationSeconds: number;
  closedAt?: string | null;
  currentBidderCode?: string | null;
  serverTime: string;
}

export interface BidHistoryItem {
  bidId: string;
  auctionId: string;
  bidderCode: string;
  amount: number;
  bidTime: string;
  status?: string;
  rejectReason?: string | null;
}

export interface BidResponse {
  bidId: string;
  auctionId: string;
  acceptedAmount: number;
  currentHighestBid: number;
  serverTime: string;
  currentEndTime: string;
  extended: boolean;
  extensionCount: number;
}

export interface Registration {
  auctionParticipantId: string;
  auctionId: string;
  userId: string;
  status: string;
  depositAmount: number;
  registeredAt: string;
  eligibleAt?: string | null;
}

export interface Eligibility {
  auctionId: string;
  eligible: boolean;
  depositStatus: string;
  eligibleAt?: string | null;
}

export interface Deposit {
  paymentId: string;
  auctionId: string;
  userId: string;
  amount: number;
  status: string;
  createdAt: string;
  paidAt?: string | null;
}

export interface Settlement {
  settlementId: string;
  auctionId: string;
  winnerUserId: string;
  winningAmount: number;
  depositDeducted: number;
  amountDue: number;
  status: string;
  createdAt: string;
  paidAt?: string | null;
}

export interface Refund {
  refundId: string;
  auctionId: string;
  userId: string;
  amount: number;
  status: string;
  createdAt: string;
  refundedAt?: string | null;
}

export interface PaymentBundle {
  deposits: Deposit[];
  settlements: Settlement[];
  refunds: Refund[];
}

export interface NotificationItem {
  notificationId: string;
  userId?: string | null;
  auctionId?: string | null;
  type: string;
  title: string;
  message: string;
  isRead: boolean;
  readAt?: string | null;
  createdAt: string;
}

export interface EmailMessageItem {
  emailMessageId: string;
  eventId: string;
  userId?: string | null;
  auctionId?: string | null;
  recipientEmail: string;
  recipientName: string;
  subject: string;
  templateName: string;
  status: string;
  retryCount: number;
  lastError?: string | null;
  createdAt: string;
  sentAt?: string | null;
}

export interface Dashboard {
  totalAuctions: number;
  openAuctions: number;
  closedAuctions: number;
  totalBids: number;
  totalWinningValue: number;
  actualRevenue: number;
  auctions: Array<Record<string, unknown>>;
}

export interface DailyTrendItem {
  date: string;
  auctions: number;
  bids: number;
  users: number;
  payments: number;
  revenue: number;
}

export interface DashboardAnalytics {
  trend: DailyTrendItem[];
  statusBreakdown: Array<{ status: string; value: number }>;
  topAuctions: Array<{
    auctionId: string;
    plateNumber: string;
    status: string;
    bidCount: number;
    highestAmount?: number | null;
    winningAmount?: number | null;
    extensionCount: number;
  }>;
  generatedAt: string;
}

export interface AuctionResult {
  auctionId: string;
  plateNumber: string;
  status: string;
  winningAmount?: number | null;
  winnerCode?: string | null;
  closedAt?: string | null;
  extensionCount: number;
}

export interface ServiceHealth {
  key: string;
  name: string;
  ok: boolean;
  latencyMs: number;
  checkedAt: string;
  error?: string;
}

export interface ToastMessage {
  id: string;
  title: string;
  message?: string;
  tone?: Tone;
}
