import { useEffect, useMemo, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { api, friendlyError } from '../api';
import { formatPlateNumber, matchesAuctionSearch } from '../plate';
import { PlateNumberInput } from '../PlateNumberInput';
import type { AdminAuditLog, AdminUser, AdminUserDetail, Auction, AuthSession, Dashboard, DashboardAnalytics, EmailMessageItem, PaymentBundle, ServiceHealth } from '../types';
import { Brand, ConfirmDialog, EmptyState, Field, formatCompactMoney, formatDateTime, formatMoney, MiniEmpty, SearchIcon, shortId, StatCard, StatusBadge, StatusPill, toLocalInput } from '../shared';
import type { Navigate, Notify } from '../shared';

type Section = 'overview' | 'auctions' | 'users' | 'payments' | 'emails' | 'audit' | 'system';
type PendingAction = { kind: 'lock' | 'unlock' | 'role' | 'revoke' | 'unlock-login'; user: AdminUser; nextRole?: 'Admin' | 'Bidder' } | null;
type PendingAuctionAction = { action: 'close' | 'cancel'; item: Auction } | null;
const emptyPayments: PaymentBundle = { deposits: [], settlements: [], refunds: [] };
const emptyAnalytics: DashboardAnalytics = { trend: [], statusBreakdown: [], topAuctions: [], generatedAt: '' };

export function AdminPage({ auth, auctions, dashboard, refresh, navigate, notify }: { auth: AuthSession | null; auctions: Auction[]; dashboard: Dashboard; refresh: (showLoading?: boolean) => Promise<void>; navigate: Navigate; notify: Notify }) {
  const [section, setSection] = useState<Section>('overview');
  const [sidebarOpen, setSidebarOpen] = useState(false);
  const [notificationOpen, setNotificationOpen] = useState(false);
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [payments, setPayments] = useState<PaymentBundle>(emptyPayments);
  const [analytics, setAnalytics] = useState<DashboardAnalytics>(emptyAnalytics);
  const [auditLogs, setAuditLogs] = useState<AdminAuditLog[]>([]);
  const [emails, setEmails] = useState<EmailMessageItem[]>([]);
  const [health, setHealth] = useState<ServiceHealth[]>([]);
  const [userSearch, setUserSearch] = useState('');
  const [adminSearch, setAdminSearch] = useState('');
  const [userRole, setUserRole] = useState('All');
  const [userStatus, setUserStatus] = useState('All');
  const [userPage, setUserPage] = useState(1);
  const [selectedUser, setSelectedUser] = useState<AdminUserDetail | null>(null);
  const [pendingAction, setPendingAction] = useState<PendingAction>(null);
  const [pendingAuctionAction, setPendingAuctionAction] = useState<PendingAuctionAction>(null);
  const [showCreate, setShowCreate] = useState(false);
  const [editingAuction, setEditingAuction] = useState<Auction | null>(null);
  const [working, setWorking] = useState(false);
  const [workingId, setWorkingId] = useState('');
  const [lastRefresh, setLastRefresh] = useState(new Date());
  const settlementStatusRef = useRef<Record<string, string>>({});

  const token = auth?.accessToken ?? '';
  const isAdmin = auth?.role === 'Admin';
  const quickSearch = adminSearch.trim().toLowerCase();

  function applyPayments(nextPayments: PaymentBundle, announceChanges = false) {
    const previousStatuses = settlementStatusRef.current;

    if (announceChanges) {
      nextPayments.settlements.forEach((item) => {
        const previousStatus = previousStatuses[item.settlementId];
        if (previousStatus && previousStatus !== 'Paid' && item.status === 'Paid') {
          notify('Có thanh toán mới', `Người thắng đã thanh toán ${formatMoney(item.amountDue)}.`, 'success');
        }
      });
    }

    settlementStatusRef.current = Object.fromEntries(
      nextPayments.settlements.map((item) => [item.settlementId, item.status])
    );
    setPayments(nextPayments);
  }

  async function loadCore() {
    if (!token) return;
    setWorking(true);
    const [userResult, paymentResult, analyticsResult, emailResult] = await Promise.allSettled([
      api.listAdminUsers(token),
      api.getAdminPayments(token),
      api.getDashboardAnalytics(14),
      api.getAdminEmails(token)
    ]);
    if (userResult.status === 'fulfilled') setUsers(userResult.value); else notify('Không tải được người dùng', friendlyError(userResult.reason), 'warning');
    if (paymentResult.status === 'fulfilled') applyPayments(paymentResult.value, false); else notify('Không tải được thanh toán', friendlyError(paymentResult.reason), 'warning');
    if (analyticsResult.status === 'fulfilled') setAnalytics(analyticsResult.value); else notify('Không tải được biểu đồ', friendlyError(analyticsResult.reason), 'warning');
    if (emailResult.status === 'fulfilled') setEmails(emailResult.value); else notify('Không tải được email', friendlyError(emailResult.reason), 'warning');
    setLastRefresh(new Date());
    setWorking(false);
  }

  useEffect(() => { if (isAdmin) void loadCore(); }, [token, isAdmin]);
  useEffect(() => {
    if (!isAdmin || !token) return;
    if (section === 'audit') api.getAuditLogs(token, { pageSize: 100 }).then((value) => setAuditLogs(value.items)).catch((error) => notify('Không tải được nhật ký', friendlyError(error), 'error'));
    if (section === 'emails') api.getAdminEmails(token).then(setEmails).catch((error) => notify('Không tải được email', friendlyError(error), 'error'));
    if (section === 'system') api.getSystemHealth().then(setHealth).catch((error) => notify('Không kiểm tra được hệ thống', friendlyError(error), 'error'));
  }, [section, token, isAdmin]);


  useEffect(() => {
    if (!isAdmin || !token) return;
    const timer = window.setInterval(() => {
      api.getAdminPayments(token).then((value) => applyPayments(value, true)).catch(() => undefined);
    }, 15000);
    return () => window.clearInterval(timer);
  }, [token, isAdmin]);

  const filteredAuctions = useMemo(() => auctions.filter((auction) => {
    if (!quickSearch) return true;
    return matchesAuctionSearch(auction.plateNumber, auction.provinceCode, auction.description, quickSearch)
      || auction.status.toLowerCase().includes(quickSearch)
      || auction.vehicleType.toLowerCase().includes(quickSearch);
  }), [auctions, quickSearch]);
  const filteredUsers = useMemo(() => users.filter((user) => {
    const text = `${user.fullName} ${user.email ?? ''} ${user.phoneNumber ?? ''}`.toLowerCase();
    const sectionMatch = text.includes(userSearch.toLowerCase());
    const quickMatch = !quickSearch || text.includes(quickSearch) || user.role.toLowerCase().includes(quickSearch);
    return sectionMatch && quickMatch && (userRole === 'All' || user.role === userRole) && (userStatus === 'All' || (userStatus === 'Active' ? user.isActive : !user.isActive));
  }), [users, userSearch, quickSearch, userRole, userStatus]);
  const filteredPayments = useMemo<PaymentBundle>(() => {
    if (!quickSearch) return payments;
    const includes = (...values: Array<string | number | null | undefined>) => values.some((value) => String(value ?? '').toLowerCase().includes(quickSearch));
    return {
      deposits: payments.deposits.filter((item) => includes(item.auctionId, item.userId, item.status, item.amount)),
      settlements: payments.settlements.filter((item) => includes(item.auctionId, item.winnerUserId, item.status, item.amountDue)),
      refunds: payments.refunds.filter((item) => includes(item.auctionId, item.userId, item.status, item.amount))
    };
  }, [payments, quickSearch]);
  const filteredEmails = useMemo(() => {
    if (!quickSearch) return emails;
    return emails.filter((item) => `${item.recipientName} ${item.recipientEmail} ${item.templateName} ${item.subject} ${item.status} ${item.lastError ?? ''}`.toLowerCase().includes(quickSearch));
  }, [emails, quickSearch]);
  const filteredAuditLogs = useMemo(() => {
    if (!quickSearch) return auditLogs;
    return auditLogs.filter((item) => `${item.actorName} ${item.action} ${item.targetType} ${item.targetName ?? ''} ${item.reason ?? ''} ${item.correlationId ?? ''}`.toLowerCase().includes(quickSearch));
  }, [auditLogs, quickSearch]);
  const filteredHealth = useMemo(() => {
    if (!quickSearch) return health;
    return health.filter((item) => `${item.key} ${item.name} ${item.ok ? 'healthy' : 'unavailable'} ${item.error ?? ''}`.toLowerCase().includes(quickSearch));
  }, [health, quickSearch]);
  const pageSize = 8;
  const totalUserPages = Math.max(1, Math.ceil(filteredUsers.length / pageSize));
  const pagedUsers = filteredUsers.slice((userPage - 1) * pageSize, userPage * pageSize);
  const activeUsers = users.filter((item) => item.isActive).length;
  const verifiedUsers = users.filter((item) => item.emailVerified && item.phoneVerified).length;
  const pendingRefunds = payments.refunds.filter((item) => item.status === 'Pending');
  const pendingSettlements = payments.settlements.filter((item) => item.status !== 'Paid');
  const unreadEmails = emails.filter((item) => !['Sent', 'Logged', 'Skipped'].includes(item.status)).length;
  const closingAuctions = auctions.filter((item) => item.status === 'Closing');
  const adminNotificationCount = pendingRefunds.length + pendingSettlements.length + unreadEmails + closingAuctions.length;

  if (!auth) return <div className="page-container"><EmptyState title="Bạn chưa đăng nhập" message="Đăng nhập bằng tài khoản quản trị để tiếp tục." actionLabel="Đăng nhập" onAction={() => navigate('/login')} /></div>;
  if (!isAdmin) return <div className="page-container"><EmptyState title="Không có quyền truy cập" message="Khu vực này chỉ dành cho quản trị viên." actionLabel="Về trang đấu giá" onAction={() => navigate('/auctions')} /></div>;

  async function openUser(userId: string) {
    setWorkingId(userId);
    try { setSelectedUser(await api.getAdminUser(token, userId)); }
    catch (error) { notify('Không tải được chi tiết người dùng', friendlyError(error), 'error'); }
    finally { setWorkingId(''); }
  }

  async function executeAction(reason?: string) {
    if (!pendingAction) return;
    const { user, kind, nextRole } = pendingAction;
    setWorking(true);
    try {
      let updated: AdminUser | null = null;
      if (kind === 'lock') updated = await api.updateAdminUser(token, user.userId, { isActive: false, reason });
      if (kind === 'unlock') updated = await api.updateAdminUser(token, user.userId, { isActive: true, reason });
      if (kind === 'role' && nextRole) updated = await api.updateAdminUser(token, user.userId, { role: nextRole, reason });
      if (kind === 'unlock-login') updated = await api.unlockUserLogin(token, user.userId, reason);
      if (kind === 'revoke') await api.revokeUserSessions(token, user.userId, reason);
      if (updated) setUsers((items) => items.map((item) => item.userId === updated!.userId ? updated! : item));
      notify('Đã cập nhật người dùng', actionSuccessLabel(kind, user.fullName), 'success');
      setPendingAction(null);
      if (selectedUser?.user.userId === user.userId) setSelectedUser(await api.getAdminUser(token, user.userId));
    } catch (error) { notify('Thao tác thất bại', friendlyError(error), 'error'); }
    finally { setWorking(false); }
  }

  async function requestAuctionAction(item: Auction, action: 'publish' | 'open' | 'close' | 'cancel') {
    if (action === 'close' || action === 'cancel') {
      setPendingAuctionAction({ item, action });
      return;
    }
    await auctionAction(item, action);
  }

  async function auctionAction(item: Auction, action: 'publish' | 'open' | 'close' | 'cancel') {
    setWorkingId(item.auctionId);
    try {
      if (action === 'publish') await api.publishAuction(token, item.auctionId);
      if (action === 'open') await api.openAuction(token, item.auctionId);
      if (action === 'close') await api.closeAuction(token, item.auctionId);
      if (action === 'cancel') await api.cancelAuction(token, item.auctionId);
      notify('Đã cập nhật phiên', `Thao tác ${action} đã được ghi nhận.`, 'success'); await refresh(false);
    } catch (error) { notify('Thao tác thất bại', friendlyError(error), 'error'); }
    finally { setWorkingId(''); }
  }

  async function executePendingAuctionAction() {
    if (!pendingAuctionAction) return;
    const next = pendingAuctionAction;
    await auctionAction(next.item, next.action);
    setPendingAuctionAction(null);
  }

  async function refund(id: string) { try { await api.confirmRefund(token, id); notify('Đã hoàn tiền', 'Trạng thái hoàn tiền đã được cập nhật.', 'success'); applyPayments(await api.getAdminPayments(token), false); } catch (error) { notify('Không thể hoàn tiền', friendlyError(error), 'error'); } }

  function exportUsers() {
    const rows = [['Họ tên', 'Email', 'Số điện thoại', 'Vai trò', 'Email verified', 'Phone verified', 'Trạng thái', 'Ngày tạo'], ...filteredUsers.map((user) => [user.fullName, user.email ?? '', user.phoneNumber ?? '', user.role, String(user.emailVerified), String(user.phoneVerified), user.isActive ? 'Active' : 'Locked', user.createdAt])];
    downloadCsv('biensovn-users.csv', rows);
  }

  const navigation: Array<[Section, string, string, number?]> = [
    ['overview', 'Tổng quan', '▦'], ['auctions', 'Phiên đấu giá', '⌁', auctions.length], ['users', 'Người dùng', '◉', users.length], ['payments', 'Thanh toán', '₫', pendingRefunds.length + pendingSettlements.length], ['emails', 'Email hệ thống', '✉', unreadEmails], ['audit', 'Nhật ký quản trị', '▤'], ['system', 'Tình trạng hệ thống', '●']
  ];

  return <div className="admin-shell">
    <aside className={sidebarOpen ? 'admin-sidebar open' : 'admin-sidebar'}><div className="admin-brand"><Brand navigate={navigate} compact /><span>ADMIN CONSOLE</span></div><nav>{navigation.map(([value, label, icon, count]) => <button key={value} type="button" className={section === value ? 'active' : ''} onClick={() => { setSection(value); setSidebarOpen(false); }}><span>{icon}</span><b>{label}</b>{count !== undefined && <i>{count}</i>}</button>)}</nav><div className="admin-sidebar-bottom"><button type="button" onClick={() => navigate('/')}>↗ Mở website</button><div><span>{auth.fullName.charAt(0)}</span><p><strong>{auth.fullName}</strong><small>{auth.email}</small></p></div></div></aside>
    <div className="admin-main"><header className="admin-topbar"><button type="button" className="admin-menu-toggle" onClick={() => setSidebarOpen((value) => !value)}>☰</button><div><small>TRUNG TÂM ĐIỀU HÀNH / {sectionLabel(section)}</small><h1>{sectionLabel(section)}</h1></div><div className="admin-top-actions"><label><SearchIcon /><input value={adminSearch} onChange={(event) => setAdminSearch(event.target.value)} placeholder={`Tìm trong ${sectionLabel(section).toLowerCase()}...`} aria-label="Tìm nhanh trong trang quản trị" /></label><div className="admin-notification"><button type="button" className="icon-button" aria-label="Thông báo quản trị" aria-expanded={notificationOpen} onClick={() => setNotificationOpen((value) => !value)}>🔔{adminNotificationCount > 0 && <i>{adminNotificationCount > 99 ? '99+' : adminNotificationCount}</i>}</button>{notificationOpen && <div className="admin-notification-menu"><header><div><strong>Thông báo</strong><small>{adminNotificationCount} đầu việc cần chú ý</small></div><button type="button" aria-label="Đóng thông báo" onClick={() => setNotificationOpen(false)}>×</button></header><div className="admin-notification-list">{pendingSettlements.length > 0 && <button type="button" onClick={() => { setSection('payments'); setNotificationOpen(false); }}><span className="notification-icon warning">₫</span><div><strong>Thanh toán người trúng</strong><small>{pendingSettlements.length} khoản chưa hoàn tất</small></div></button>}{pendingRefunds.length > 0 && <button type="button" onClick={() => { setSection('payments'); setNotificationOpen(false); }}><span className="notification-icon warning">↩</span><div><strong>Hoàn tiền đặt trước</strong><small>{pendingRefunds.length} khoản đang chờ xác nhận</small></div></button>}{unreadEmails > 0 && <button type="button" onClick={() => { setSection('emails'); setNotificationOpen(false); }}><span className="notification-icon danger">✉</span><div><strong>Email chưa gửi thành công</strong><small>{unreadEmails} email cần kiểm tra</small></div></button>}{closingAuctions.length > 0 && <button type="button" onClick={() => { setSection('auctions'); setNotificationOpen(false); }}><span className="notification-icon info">⌁</span><div><strong>Phiên đang chốt kết quả</strong><small>{closingAuctions.length} phiên cần theo dõi</small></div></button>}{adminNotificationCount === 0 && <div className="admin-notification-empty"><span>✓</span><strong>Không có thông báo mới</strong><small>Mọi công việc hiện đã được xử lý.</small></div>}</div></div>}</div><button type="button" className="admin-avatar">{auth.fullName.charAt(0)}</button></div></header><main className="admin-content">
      {quickSearch && <AdminSearchSummary query={adminSearch} counts={{ auctions: filteredAuctions.length, users: filteredUsers.length, payments: filteredPayments.refunds.length + filteredPayments.settlements.length + filteredPayments.deposits.length, emails: filteredEmails.length, audit: filteredAuditLogs.length, system: filteredHealth.length }} onSection={setSection} onClear={() => setAdminSearch('')} />}
      {section === 'overview' && <Overview dashboard={dashboard} analytics={analytics} auctions={auctions} users={users} activeUsers={activeUsers} verifiedUsers={verifiedUsers} pendingRefunds={pendingRefunds.length} pendingSettlements={pendingSettlements.length} working={working} lastRefresh={lastRefresh} onRefresh={loadCore} onSection={setSection} onCreate={() => setShowCreate(true)} navigate={navigate} />}
      {section === 'auctions' && <AuctionsAdmin auctions={filteredAuctions} workingId={workingId} navigate={navigate} onCreate={() => setShowCreate(true)} onEdit={setEditingAuction} onRefresh={() => refresh(false)} onAction={requestAuctionAction} />}
      {section === 'users' && <section className="admin-panel"><PanelHeader title="Quản lý người dùng" text="Kiểm soát tài khoản, xác thực, vai trò và phiên đăng nhập." actions={<><button type="button" className="secondary-action" onClick={exportUsers}>Xuất CSV</button><button type="button" className="primary-action" onClick={loadCore}>Làm mới</button></>} /><div className="admin-filterbar"><label className="large-search"><SearchIcon /><input value={userSearch} onChange={(event) => { setUserSearch(event.target.value); setUserPage(1); }} placeholder="Tìm tên, email hoặc số điện thoại" /></label><select value={userRole} onChange={(event) => { setUserRole(event.target.value); setUserPage(1); }}><option value="All">Tất cả vai trò</option><option value="Admin">Admin</option><option value="Bidder">Bidder</option></select><select value={userStatus} onChange={(event) => { setUserStatus(event.target.value); setUserPage(1); }}><option value="All">Tất cả trạng thái</option><option value="Active">Đang hoạt động</option><option value="Inactive">Đã khóa</option></select></div><div className="data-table user-table"><div className="data-row head"><span>Người dùng</span><span>Liên hệ</span><span>Xác thực</span><span>Vai trò</span><span>Trạng thái</span><span>Đăng nhập cuối</span><span /></div>{pagedUsers.map((user) => <div className="data-row" key={user.userId}><div className="user-cell"><span>{user.fullName.charAt(0).toUpperCase()}</span><p><strong>{user.fullName}</strong><small>{user.createdMethod} · {formatDateTime(user.createdAt)}</small></p></div><div><strong>{user.email || 'Chưa có email'}</strong><small>{user.phoneNumber || 'Chưa có SĐT'}</small></div><div className="verify-stack"><span className={user.emailVerified ? 'ok' : ''}>{user.emailVerified ? '✓' : '○'} Email</span><span className={user.phoneVerified ? 'ok' : ''}>{user.phoneVerified ? '✓' : '○'} SĐT</span></div><StatusPill value={user.role} /><StatusPill value={user.isActive ? 'Active' : 'Locked'} /><span>{formatDateTime(user.lastLoginAt)}{user.lockedUntil && <small>Tạm khóa đến {formatDateTime(user.lockedUntil)}</small>}</span><button type="button" className="more-button" disabled={workingId === user.userId} onClick={() => void openUser(user.userId)}>•••</button></div>)}</div>{!pagedUsers.length && <MiniEmpty text="Không tìm thấy người dùng phù hợp." />}<Pagination page={userPage} totalPages={totalUserPages} total={filteredUsers.length} onChange={setUserPage} /></section>}
      {section === 'payments' && <PaymentsAdmin payments={filteredPayments} onRefresh={() => api.getAdminPayments(token).then((value) => applyPayments(value, false))} onRefund={refund} />}
      {section === 'emails' && <EmailsAdmin items={filteredEmails} onRefresh={() => api.getAdminEmails(token).then(setEmails)} />}
      {section === 'audit' && <AuditAdmin items={filteredAuditLogs} onRefresh={() => api.getAuditLogs(token, { pageSize: 100 }).then((value) => setAuditLogs(value.items))} />}
      {section === 'system' && <SystemAdmin items={filteredHealth} onRefresh={() => api.getSystemHealth().then(setHealth)} />}
    </main></div>
    {selectedUser && <UserDrawer detail={selectedUser} close={() => setSelectedUser(null)} onAction={setPendingAction} />}
    {pendingAction && <ConfirmDialog title={actionTitle(pendingAction)} message={actionMessage(pendingAction)} confirmLabel={actionConfirmLabel(pendingAction.kind)} danger={pendingAction.kind === 'lock'} reasonLabel="Lý do thao tác" onCancel={() => setPendingAction(null)} onConfirm={(reason) => void executeAction(reason)} working={working} />}
    {pendingAuctionAction && <ConfirmDialog title={auctionActionTitle(pendingAuctionAction)} message={auctionActionMessage(pendingAuctionAction)} confirmLabel={pendingAuctionAction.action === 'close' ? 'Đóng phiên' : 'Hủy phiên'} danger onCancel={() => setPendingAuctionAction(null)} onConfirm={() => void executePendingAuctionAction()} working={workingId === pendingAuctionAction.item.auctionId} />}
    {showCreate && <CreateAuctionModal token={token} close={() => setShowCreate(false)} afterCreate={async () => { setShowCreate(false); await refresh(false); }} notify={notify} />}
    {editingAuction && <CreateAuctionModal token={token} auction={editingAuction} close={() => setEditingAuction(null)} afterCreate={async () => { setEditingAuction(null); await refresh(false); }} notify={notify} />}
  </div>;
}

function Overview({ dashboard, analytics, auctions, users, activeUsers, verifiedUsers, pendingRefunds, pendingSettlements, working, lastRefresh, onRefresh, onSection, onCreate, navigate }: { dashboard: Dashboard; analytics: DashboardAnalytics; auctions: Auction[]; users: AdminUser[]; activeUsers: number; verifiedUsers: number; pendingRefunds: number; pendingSettlements: number; working: boolean; lastRefresh: Date; onRefresh: () => Promise<void>; onSection: (section: Section) => void; onCreate: () => void; navigate: Navigate }) {
  const open = auctions.filter((item) => item.status === 'Open').length;
  return <><div className="admin-page-heading"><div><span className="eyebrow">TỔNG QUAN VẬN HÀNH</span><h2>Xin chào, Quản trị viên</h2><p>Dữ liệu đồng bộ từ Auth, Auction, Payment và Report Service.</p></div><div><small>Cập nhật {lastRefresh.toLocaleTimeString('vi-VN')}</small><button type="button" className="secondary-action" disabled={working} onClick={() => void onRefresh()}>↻ Làm mới</button><button type="button" className="primary-action" onClick={onCreate}>+ Tạo phiên mới</button></div></div><div className="admin-stats modern"><StatCard label="Tổng phiên" value={dashboard.totalAuctions} icon="▣" delta={`${open} đang mở`} /><StatCard label="Người dùng" value={users.length} icon="◉" delta={`${activeUsers} hoạt động`} /><StatCard label="Lượt trả giá" value={dashboard.totalBids} icon="⌁" delta="Thời gian thực" /><StatCard label="Doanh thu" value={formatCompactMoney(dashboard.actualRevenue)} icon="₫" delta="Từ giao dịch" /></div><div className="dashboard-grid-modern"><section className="admin-panel chart-panel wide"><PanelHeader title="Hoạt động 14 ngày" text="Số lượt bid và người dùng mới theo read model CQRS." /><TrendChart data={analytics.trend} /></section><section className="admin-panel chart-panel"><PanelHeader title="Trạng thái phiên" text="Phân bổ trạng thái hiện tại." /><DonutChart data={analytics.statusBreakdown} /></section><section className="admin-panel"><PanelHeader title="Phiên nổi bật" text="Xếp theo số lượt trả giá." actions={<button type="button" className="text-button" onClick={() => onSection('auctions')}>Xem tất cả</button>} />{analytics.topAuctions.length ? analytics.topAuctions.slice(0, 5).map((item, index) => <button className="leader-row" type="button" key={item.auctionId} onClick={() => navigate(`/room/${item.auctionId}`)}><span>{index + 1}</span><strong>{formatPlateNumber(item.plateNumber)}</strong><small>{item.bidCount} lượt bid</small><b>{formatMoney(item.highestAmount ?? item.winningAmount ?? 0)}</b></button>) : <MiniEmpty text="Chưa có dữ liệu thống kê." />}</section><section className="admin-panel"><PanelHeader title="Người dùng & xác thực" text="Chất lượng dữ liệu tài khoản." /><div className="metric-list"><Metric label="Đang hoạt động" value={activeUsers} total={Math.max(users.length, 1)} /><Metric label="Xác thực đủ 2 kênh" value={verifiedUsers} total={Math.max(users.length, 1)} /><Metric label="Quản trị viên" value={users.filter((item) => item.role === 'Admin').length} total={Math.max(users.length, 1)} /></div></section><section className="admin-panel alert-panel"><PanelHeader title="Cần xử lý" text="Các đầu việc còn tồn đọng." /><button type="button" onClick={() => onSection('payments')}><span className={pendingRefunds ? 'warning-dot' : 'ok-dot'} />{pendingRefunds} khoản hoàn cọc chờ xác nhận</button><button type="button" onClick={() => onSection('payments')}><span className={pendingSettlements ? 'warning-dot' : 'ok-dot'} />{pendingSettlements} thanh toán người trúng chưa hoàn tất</button><button type="button" onClick={() => onSection('auctions')}><span className={auctions.some((item) => item.status === 'Closing') ? 'warning-dot' : 'ok-dot'} />{auctions.filter((item) => item.status === 'Closing').length} phiên đang chốt kết quả</button></section></div></>;
}

function AdminSearchSummary({ query, counts, onSection, onClear }: { query: string; counts: Record<'auctions' | 'users' | 'payments' | 'emails' | 'audit' | 'system', number>; onSection: (section: Section) => void; onClear: () => void }) {
  const items: Array<[Section, string, number]> = [
    ['auctions', 'Phiên', counts.auctions],
    ['users', 'Người dùng', counts.users],
    ['payments', 'Thanh toán', counts.payments],
    ['emails', 'Email', counts.emails],
    ['audit', 'Nhật ký', counts.audit],
    ['system', 'Hệ thống', counts.system]
  ];
  return <section className="admin-search-summary"><div><strong>Tìm nhanh: {query.trim()}</strong><small>Kết quả được áp dụng cho từng phân hệ quản trị.</small></div><div>{items.map(([section, label, count]) => <button key={section} type="button" onClick={() => onSection(section)}><span>{count}</span>{label}</button>)}</div><button type="button" onClick={onClear}>Xóa</button></section>;
}

function AuctionsAdmin({
  auctions,
  workingId,
  navigate,
  onCreate,
  onEdit,
  onRefresh,
  onAction
}: {
  auctions: Auction[];
  workingId: string;
  navigate: Navigate;
  onCreate: () => void;
  onEdit: (item: Auction) => void;
  onRefresh: () => Promise<void>;
  onAction: (item: Auction, action: 'publish' | 'open' | 'close' | 'cancel') => Promise<void>;
}) {
  return <section className="admin-panel">
    <PanelHeader title="Phiên đấu giá" text="Tạo, chỉnh sửa và điều hành vòng đời phiên." actions={<><button className="secondary-action" type="button" onClick={() => void onRefresh()}>Làm mới</button><button className="primary-action" type="button" onClick={onCreate}>+ Tạo phiên</button></>} />
    <div className="data-table auction-admin-table">
      <div className="data-row head"><span>Biển số</span><span>Trạng thái</span><span>Thời gian</span><span>Giá khởi điểm</span><span>Đăng ký</span><span>Gia hạn</span><span>Thao tác</span></div>
      {auctions.map((item) => {
        const editable = ['Draft', 'RegistrationOpen'].includes(item.status);
        return <div className="data-row" key={item.auctionId}>
          <div className="mini-license"><span>VN</span><strong>{formatPlateNumber(item.plateNumber)}</strong></div>
          <StatusBadge status={item.status} />
          <span>{formatDateTime(item.startTime)}<small>→ {formatDateTime(item.currentEndTime)}</small></span>
          <strong>{formatMoney(item.startingPrice)}</strong>
          <span>{item.participantCount} người</span>
          <span>{item.extensionCount} lần</span>
          <div className="row-actions">
            <button type="button" onClick={() => navigate(`/room/${item.auctionId}`)}>Xem</button>
            {editable && <button disabled={workingId === item.auctionId} type="button" onClick={() => onEdit(item)}>Sửa</button>}{item.status === 'Draft' && <button disabled={workingId === item.auctionId} type="button" onClick={() => void onAction(item, 'publish')}>Xuất bản</button>}
            {['RegistrationOpen', 'Ready'].includes(item.status) && <button disabled={workingId === item.auctionId} type="button" onClick={() => void onAction(item, 'open')}>Mở</button>}
            {item.status === 'Open' && <button disabled={workingId === item.auctionId} className="danger" type="button" onClick={() => void onAction(item, 'close')}>Đóng</button>}
            {!['Closed', 'Completed', 'Cancelled'].includes(item.status) && <button disabled={workingId === item.auctionId} type="button" onClick={() => void onAction(item, 'cancel')}>Hủy</button>}
          </div>
        </div>;
      })}
    </div>
  </section>;
}

function PaymentsAdmin({ payments, onRefresh, onRefund }: { payments: PaymentBundle; onRefresh: () => Promise<unknown>; onRefund: (id: string) => Promise<void> }) { const pendingRefunds = payments.refunds.filter((item) => item.status === 'Pending'); return <section className="admin-panel"><PanelHeader title="Thanh toán & hoàn cọc" text="Theo dõi tiền đặt trước, thanh toán trúng đấu giá và các khoản hoàn cọc." actions={<button type="button" className="primary-action" onClick={() => void onRefresh()}>Làm mới</button>} /><div className="payment-summary"><div><strong>{payments.deposits.length}</strong><span>Khoản đặt trước</span></div><div><strong>{payments.settlements.length}</strong><span>Thanh toán trúng</span></div><div><strong>{pendingRefunds.length}</strong><span>Chờ hoàn tiền</span></div></div><div className="data-table payment-admin-table"><div className="data-row head"><span>Loại</span><span>Mã phiên</span><span>Người dùng</span><span>Số tiền</span><span>Trạng thái</span><span>Thời gian</span><span /></div>{payments.refunds.map((item) => <div className="data-row" key={item.refundId}><strong>Hoàn cọc</strong><span>{shortId(item.auctionId)}</span><span>{shortId(item.userId)}</span><strong>{formatMoney(item.amount)}</strong><StatusPill value={item.status} /><span>{formatDateTime(item.createdAt)}</span>{item.status === 'Pending' ? <button type="button" className="primary-action small" onClick={() => void onRefund(item.refundId)}>Xác nhận hoàn</button> : <span>—</span>}</div>)}{payments.settlements.map((item) => <div className="data-row" key={item.settlementId}><strong>Thanh toán trúng</strong><span>{shortId(item.auctionId)}</span><span>{shortId(item.winnerUserId)}</span><strong>{formatMoney(item.amountDue)}</strong><StatusPill value={item.status} /><span>{formatDateTime(item.createdAt)}</span><span>—</span></div>)}</div>{!payments.refunds.length && !payments.settlements.length && <MiniEmpty text="Chưa có giao dịch." />}</section>; }

function EmailsAdmin({ items, onRefresh }: { items: EmailMessageItem[]; onRefresh: () => Promise<unknown> }) { return <section className="admin-panel"><PanelHeader title="Email hệ thống" text="Theo dõi hàng đợi email OTP, chào mừng và thông báo người thắng." actions={<button type="button" className="primary-action" onClick={() => void onRefresh()}>Làm mới</button>} /><div className="data-table email-table"><div className="data-row head"><span>Người nhận</span><span>Template</span><span>Tiêu đề</span><span>Trạng thái</span><span>Retry</span><span>Thời gian</span></div>{items.map((item) => <div className="data-row" key={item.emailMessageId}><div><strong>{item.recipientName}</strong><small>{item.recipientEmail}</small></div><StatusPill value={item.templateName} /><span>{item.subject}<small>{item.lastError}</small></span><StatusPill value={item.status} /><span>{item.retryCount}</span><span>{formatDateTime(item.sentAt ?? item.createdAt)}</span></div>)}</div>{!items.length && <MiniEmpty text="Chưa có email trong hàng đợi." />}</section>; }

function AuditAdmin({ items, onRefresh }: { items: AdminAuditLog[]; onRefresh: () => Promise<unknown> }) { return <section className="admin-panel"><PanelHeader title="Nhật ký quản trị" text="Mọi thay đổi quyền, khóa tài khoản và thu hồi phiên đều được lưu vết." actions={<button type="button" className="primary-action" onClick={() => void onRefresh()}>Làm mới</button>} /><div className="audit-timeline">{items.map((item) => <article key={item.adminAuditLogId}><span>{auditIcon(item.action)}</span><div><header><strong>{item.actorName}</strong><StatusPill value={item.action} /><time>{formatDateTime(item.createdAt)}</time></header><p>{auditDescription(item)}</p><small>IP: {item.ipAddress || 'N/A'} · Correlation: {item.correlationId || 'N/A'}</small>{item.reason && <blockquote>Lý do: {item.reason}</blockquote>}</div></article>)}</div>{!items.length && <MiniEmpty text="Chưa có hoạt động quản trị." />}</section>; }

function SystemAdmin({ items, onRefresh }: { items: ServiceHealth[]; onRefresh: () => Promise<unknown> }) { const healthy = items.filter((item) => item.ok).length; return <section className="admin-panel"><PanelHeader title="Tình trạng hệ thống" text="Health check qua API Gateway tới từng microservice." actions={<button type="button" className="primary-action" onClick={() => void onRefresh()}>Kiểm tra lại</button>} /><div className={healthy === items.length && items.length ? 'system-banner healthy' : 'system-banner warning'}><span>{healthy === items.length && items.length ? '✓' : '!'}</span><div><strong>{items.length ? `${healthy}/${items.length} dịch vụ hoạt động` : 'Chưa kiểm tra'}</strong><p>{items.length ? 'Kết quả được lấy trực tiếp từ endpoint /health của từng service.' : 'Nhấn Kiểm tra lại để tải trạng thái.'}</p></div></div><div className="health-grid">{items.map((item) => <article className={item.ok ? 'health-card ok' : 'health-card down'} key={item.key}><header><span>{item.ok ? '●' : '×'}</span><StatusPill value={item.ok ? 'Healthy' : 'Unavailable'} /></header><h3>{item.name}</h3><p>{item.ok ? `Phản hồi trong ${item.latencyMs} ms` : item.error}</p><small>Kiểm tra {formatDateTime(item.checkedAt)}</small></article>)}</div><div className="infra-grid"><InfraCard title="SQL Server" text="Database-per-service: AuthDB, AuctionDB, BiddingDB, PaymentDB, NotificationDB, ReportDB" /><InfraCard title="RabbitMQ" text="Exchange auction.events, Outbox Publisher và consumer idempotent." /><InfraCard title="Redis" text="Distributed lock cho engine đặt giá và chống race condition." /></div></section>; }

function UserDrawer({ detail, close, onAction }: { detail: AdminUserDetail; close: () => void; onAction: (action: PendingAction) => void }) { const user = detail.user; return <div className="drawer-backdrop" onMouseDown={close}><aside className="user-drawer" onMouseDown={(event) => event.stopPropagation()}><header><div className="drawer-user"><span>{user.fullName.charAt(0).toUpperCase()}</span><div><h2>{user.fullName}</h2><p>{user.email || user.phoneNumber}</p></div></div><button type="button" onClick={close}>×</button></header><div className="drawer-status"><StatusPill value={user.role} /><StatusPill value={user.isActive ? 'Active' : 'Locked'} />{user.emailVerified && user.phoneVerified && <StatusPill value="Fully verified" />}</div><section><h3>Thông tin tài khoản</h3><DrawerLine label="User ID" value={user.userId} /><DrawerLine label="Email" value={user.email || 'Chưa có'} /><DrawerLine label="Số điện thoại" value={user.phoneNumber || 'Chưa có'} /><DrawerLine label="Phương thức tạo" value={user.createdMethod} /><DrawerLine label="Ngày tạo" value={formatDateTime(user.createdAt)} /><DrawerLine label="Đăng nhập cuối" value={formatDateTime(user.lastLoginAt)} /><DrawerLine label="Đổi mật khẩu" value={formatDateTime(user.passwordChangedAt)} /></section><section><h3>Trạng thái bảo mật</h3><div className="drawer-security"><span className={user.emailVerified ? 'ok' : ''}>{user.emailVerified ? '✓' : '!'} Email {user.emailVerified ? 'đã xác thực' : 'chưa xác thực'}</span><span className={user.phoneVerified ? 'ok' : ''}>{user.phoneVerified ? '✓' : '!'} SĐT {user.phoneVerified ? 'đã xác thực' : 'chưa xác thực'}</span><span className={!user.lockedUntil ? 'ok' : ''}>{user.lockedUntil ? `! Tạm khóa đến ${formatDateTime(user.lockedUntil)}` : '✓ Không bị khóa đăng nhập'}</span></div></section><section><h3>Thao tác quản trị</h3><div className="drawer-actions"><button type="button" onClick={() => onAction({ kind: 'role', user, nextRole: user.role === 'Admin' ? 'Bidder' : 'Admin' })}>Đổi thành {user.role === 'Admin' ? 'Bidder' : 'Admin'}</button><button type="button" onClick={() => onAction({ kind: 'revoke', user })}>Thu hồi mọi phiên đăng nhập</button>{user.lockedUntil && <button type="button" onClick={() => onAction({ kind: 'unlock-login', user })}>Mở khóa đăng nhập tạm thời</button>}<button type="button" className={user.isActive ? 'danger' : ''} onClick={() => onAction({ kind: user.isActive ? 'lock' : 'unlock', user })}>{user.isActive ? 'Khóa tài khoản' : 'Mở khóa tài khoản'}</button></div></section><section><h3>Nhật ký gần đây</h3>{detail.auditLogs.length ? detail.auditLogs.map((item) => <div className="drawer-audit" key={item.adminAuditLogId}><span>{auditIcon(item.action)}</span><div><strong>{item.action}</strong><small>{formatDateTime(item.createdAt)} · {item.actorName}</small>{item.reason && <p>{item.reason}</p>}</div></div>) : <MiniEmpty text="Chưa có thao tác quản trị trên tài khoản này." />}</section></aside></div>; }

function CreateAuctionModal({ token, auction, close, afterCreate, notify }: { token: string; auction?: Auction; close: () => void; afterCreate: () => Promise<void>; notify: Notify }) {
  const now = new Date();
  const isEdit = Boolean(auction);
  const [form, setForm] = useState({
    plateNumber: formatPlateNumber(auction?.plateNumber ?? ''),
    provinceCode: auction?.provinceCode ?? '',
    vehicleType: auction?.vehicleType ?? 'Ô tô',
    description: auction?.description ?? '',
    registrationStartTime: toLocalInput(auction?.registrationStartTime ? new Date(auction.registrationStartTime) : new Date(now.getTime() - 60 * 60 * 1000)),
    registrationEndTime: toLocalInput(auction?.registrationEndTime ? new Date(auction.registrationEndTime) : new Date(now.getTime() + 30 * 60 * 1000)),
    startTime: toLocalInput(auction?.startTime ? new Date(auction.startTime) : new Date(now.getTime() + 60 * 60 * 1000)),
    endTime: toLocalInput(auction?.currentEndTime ? new Date(auction.currentEndTime) : new Date(now.getTime() + 90 * 60 * 1000)),
    startingPrice: String(auction?.startingPrice ?? 40000000),
    stepPrice: String(auction?.stepPrice ?? 5000000),
    depositAmount: String(auction?.depositAmount ?? 40000000)
  });
  const [working, setWorking] = useState(false);
  const update = (key: keyof typeof form, value: string) => setForm((current) => ({ ...current, [key]: value }));

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!/^\d{2}[A-Z] - \d{5}$/.test(form.plateNumber)) {
      notify('Biển số chưa hợp lệ', 'Nhập đúng định dạng 30K - 12345: 2 số, 1 chữ cái và 5 số.', 'warning');
      return;
    }
    setWorking(true);
    const payload = {
      ...form,
      provinceCode: form.plateNumber.slice(0, 2),
      registrationStartTime: new Date(form.registrationStartTime).toISOString(),
      registrationEndTime: new Date(form.registrationEndTime).toISOString(),
      startTime: new Date(form.startTime).toISOString(),
      endTime: new Date(form.endTime).toISOString(),
      startingPrice: Number(form.startingPrice),
      stepPrice: Number(form.stepPrice),
      depositAmount: Number(form.depositAmount),
      extensionThresholdSeconds: 30,
      extensionDurationSeconds: 30,
      publish: !auction
    };

    try {
      if (auction) await api.updateAuction(token, auction.auctionId, payload);
      else await api.createAuction(token, payload);
      notify(isEdit ? 'Đã cập nhật phiên' : 'Tạo phiên thành công', `${form.plateNumber} đã được lưu.`, 'success');
      await afterCreate();
    } catch (error) {
      notify(isEdit ? 'Không thể cập nhật phiên' : 'Không thể tạo phiên', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }

  return <div className="modal-backdrop" onMouseDown={close}><div className="modal-card create-auction-modal" onMouseDown={(event) => event.stopPropagation()}><div className="modal-heading"><div><span className="eyebrow">{isEdit ? 'CHỈNH SỬA PHIÊN' : 'PHIÊN MỚI'}</span><h2>{isEdit ? 'Sửa phiên đấu giá' : 'Tạo phiên đấu giá'}</h2></div><button type="button" onClick={close}>×</button></div><form onSubmit={submit}><div className="form-grid two"><PlateNumberInput value={form.plateNumber} onChange={(value) => update('plateNumber', value)} /><Field label="Mã tỉnh"><input readOnly value={form.plateNumber.slice(0, 2).replace(/\D/g, '')} /></Field></div><div className="form-grid two"><Field label="Loại xe"><input required value={form.vehicleType} onChange={(event) => update('vehicleType', event.target.value)} /></Field><Field label="Mô tả"><input required value={form.description} onChange={(event) => update('description', event.target.value)} /></Field></div><div className="form-grid two"><Field label="Mở đăng ký"><input type="datetime-local" required value={form.registrationStartTime} onChange={(event) => update('registrationStartTime', event.target.value)} /></Field><Field label="Đóng đăng ký"><input type="datetime-local" required value={form.registrationEndTime} onChange={(event) => update('registrationEndTime', event.target.value)} /></Field></div><div className="form-grid two"><Field label="Bắt đầu đấu giá"><input type="datetime-local" required value={form.startTime} onChange={(event) => update('startTime', event.target.value)} /></Field><Field label="Kết thúc dự kiến"><input type="datetime-local" required value={form.endTime} onChange={(event) => update('endTime', event.target.value)} /></Field></div><div className="form-grid three"><Field label="Giá khởi điểm"><input inputMode="numeric" required value={form.startingPrice} onChange={(event) => update('startingPrice', event.target.value.replace(/\D/g, ''))} /></Field><Field label="Bước giá"><input inputMode="numeric" required value={form.stepPrice} onChange={(event) => update('stepPrice', event.target.value.replace(/\D/g, ''))} /></Field><Field label="Tiền đặt trước"><input inputMode="numeric" required value={form.depositAmount} onChange={(event) => update('depositAmount', event.target.value.replace(/\D/g, ''))} /></Field></div><div className="modal-actions"><button type="button" className="secondary-action" onClick={close}>Hủy</button><button type="submit" disabled={working} className="primary-action">{working ? 'Đang lưu...' : isEdit ? 'Lưu thay đổi' : 'Tạo phiên'}</button></div></form></div></div>;
}

function PanelHeader({ title, text, actions }: { title: string; text: string; actions?: React.ReactNode }) { return <div className="panel-heading modern"><div><h3>{title}</h3><p>{text}</p></div>{actions && <div className="panel-actions">{actions}</div>}</div>; }
function Pagination({ page, totalPages, total, onChange }: { page: number; totalPages: number; total: number; onChange: (page: number) => void }) { return <div className="pagination"><span>Hiển thị {total} kết quả</span><div><button type="button" disabled={page <= 1} onClick={() => onChange(page - 1)}>←</button><strong>{page} / {totalPages}</strong><button type="button" disabled={page >= totalPages} onClick={() => onChange(page + 1)}>→</button></div></div>; }
function Metric({ label, value, total }: { label: string; value: number; total: number }) { const width = `${Math.min(100, Math.round((value / Math.max(total, 1)) * 100))}%`; return <div className="metric"><div><span>{label}</span><strong>{value}</strong></div><i><b style={{ width }} /></i></div>; }
function TrendChart({ data }: { data: DashboardAnalytics['trend'] }) { const max = Math.max(1, ...data.map((item) => Math.max(item.bids, item.users))); const points = data.map((item, index) => `${(index / Math.max(data.length - 1, 1)) * 100},${90 - (item.bids / max) * 75}`).join(' '); const userPoints = data.map((item, index) => `${(index / Math.max(data.length - 1, 1)) * 100},${90 - (item.users / max) * 75}`).join(' '); return <div className="trend-chart"><div className="chart-legend"><span><i className="bid" /> Lượt bid</span><span><i className="user" /> User mới</span></div>{data.length ? <><svg viewBox="0 0 100 100" preserveAspectRatio="none"><g className="grid-lines">{[15, 35, 55, 75, 90].map((y) => <line key={y} x1="0" x2="100" y1={y} y2={y} />)}</g><polyline className="bid-line" points={points} /><polyline className="user-line" points={userPoints} /></svg><div className="chart-labels">{data.filter((_, index) => index % Math.max(1, Math.floor(data.length / 5)) === 0).map((item) => <span key={item.date}>{new Date(item.date).toLocaleDateString('vi-VN', { day: '2-digit', month: '2-digit' })}</span>)}</div></> : <MiniEmpty text="Chưa có dữ liệu xu hướng." />}</div>; }
function DonutChart({ data }: { data: DashboardAnalytics['statusBreakdown'] }) { const total = data.reduce((sum, item) => sum + item.value, 0); let cursor = 0; const colors = ['#1558dc', '#18a974', '#f5a524', '#8b5cf6', '#e34b4b', '#71819a']; const gradient = data.map((item, index) => { const start = cursor; cursor += total ? (item.value / total) * 100 : 0; return `${colors[index % colors.length]} ${start}% ${cursor}%`; }).join(', '); return <div className="donut-wrap"><div className="donut" style={{ background: total ? `conic-gradient(${gradient})` : '#edf1f7' }}><span><strong>{total}</strong><small>Tổng phiên</small></span></div><div className="donut-legend">{data.map((item, index) => <div key={item.status}><i style={{ background: colors[index % colors.length] }} /><span>{item.status}</span><strong>{item.value}</strong></div>)}</div></div>; }
function InfraCard({ title, text }: { title: string; text: string }) { return <article><span>◈</span><div><h3>{title}</h3><p>{text}</p></div></article>; }
function DrawerLine({ label, value }: { label: string; value: string }) { return <div className="drawer-line"><span>{label}</span><strong>{value}</strong></div>; }
function sectionLabel(section: Section) { return ({ overview: 'Tổng quan', auctions: 'Phiên đấu giá', users: 'Người dùng', payments: 'Thanh toán', emails: 'Email hệ thống', audit: 'Nhật ký quản trị', system: 'Tình trạng hệ thống' } as Record<Section, string>)[section]; }
function actionTitle(action: NonNullable<PendingAction>) { return action.kind === 'lock' ? 'Khóa tài khoản?' : action.kind === 'unlock' ? 'Mở khóa tài khoản?' : action.kind === 'role' ? 'Thay đổi vai trò?' : action.kind === 'revoke' ? 'Thu hồi mọi phiên?' : 'Mở khóa đăng nhập?'; }
function actionMessage(action: NonNullable<PendingAction>) { if (action.kind === 'lock') return `${action.user.fullName} sẽ không thể đăng nhập hoặc sử dụng API.`; if (action.kind === 'unlock') return `${action.user.fullName} sẽ được phép đăng nhập trở lại.`; if (action.kind === 'role') return `Vai trò của ${action.user.fullName} sẽ đổi thành ${action.nextRole}.`; if (action.kind === 'revoke') return `Mọi access token hiện tại của ${action.user.fullName} sẽ bị vô hiệu hóa.`; return `Xóa trạng thái khóa tạm thời do đăng nhập sai của ${action.user.fullName}.`; }
function actionConfirmLabel(kind: NonNullable<PendingAction>['kind']) { return kind === 'lock' ? 'Khóa tài khoản' : kind === 'unlock' ? 'Mở khóa' : kind === 'role' ? 'Đổi vai trò' : kind === 'revoke' ? 'Thu hồi phiên' : 'Mở khóa'; }
function actionSuccessLabel(kind: NonNullable<PendingAction>['kind'], name: string) { return kind === 'lock' ? `${name} đã bị khóa.` : kind === 'unlock' ? `${name} đã được mở khóa.` : kind === 'role' ? `Vai trò của ${name} đã được cập nhật.` : kind === 'revoke' ? `Phiên đăng nhập của ${name} đã bị thu hồi.` : `${name} đã được mở khóa đăng nhập.`; }
function auctionActionTitle(action: NonNullable<PendingAuctionAction>) { return action.action === 'close' ? 'Đóng phiên đấu giá?' : 'Hủy phiên đấu giá?'; }
function auctionActionMessage(action: NonNullable<PendingAuctionAction>) {
  const plate = formatPlateNumber(action.item.plateNumber);
  return action.action === 'close'
    ? `Phiên ${plate} sẽ kết thúc ngay và hệ thống sẽ chốt kết quả hiện tại.`
    : `Phiên ${plate} sẽ bị hủy và người dùng không thể tiếp tục đăng ký hoặc trả giá.`;
}
function auditIcon(action: string) { return action.includes('Lock') || action.includes('Updated') ? '◉' : action.includes('Session') ? '⌁' : '▤'; }
function auditDescription(item: AdminAuditLog) { return `${item.action} ${item.targetType}${item.targetName ? `: ${item.targetName}` : ''}.`; }
function downloadCsv(filename: string, rows: string[][]) { const content = rows.map((row) => row.map((cell) => `"${String(cell).replace(/"/g, '""')}"`).join(',')).join('\n'); const blob = new Blob([`\uFEFF${content}`], { type: 'text/csv;charset=utf-8' }); const url = URL.createObjectURL(blob); const anchor = document.createElement('a'); anchor.href = url; anchor.download = filename; anchor.click(); URL.revokeObjectURL(url); }
