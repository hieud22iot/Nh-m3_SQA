import { useEffect, useMemo, useState } from 'react';
import { api, friendlyError } from '../api';
import type { AuthSession, NotificationItem, PaymentBundle } from '../types';
import { EmptyState, formatDateTime, formatMoney, StatusPill } from '../shared';
import type { Navigate, Notify } from '../shared';

const emptyPayments: PaymentBundle = { deposits: [], settlements: [], refunds: [] };
type Tab = 'profile' | 'security' | 'history' | 'payments' | 'notifications' | 'devices';

export function AccountPage({ auth, navigate, notify }: { auth: AuthSession | null; navigate: Navigate; notify: Notify }) {
  const [tab, setTab] = useState<Tab>('profile');
  const [payments, setPayments] = useState<PaymentBundle>(emptyPayments);
  const [notifications, setNotifications] = useState<NotificationItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [payingSettlementId, setPayingSettlementId] = useState<string | null>(null);

  useEffect(() => {
    if (!auth) return;
    setLoading(true);
    Promise.all([api.getPayments(auth.accessToken), api.getNotifications(auth.accessToken)])
      .then(([paymentData, notificationData]) => { setPayments(paymentData); setNotifications(notificationData); })
      .catch((error) => notify('Không tải được dữ liệu tài khoản', friendlyError(error), 'error'))
      .finally(() => setLoading(false));
  }, [auth?.accessToken]);

  const history = useMemo(() => {
    const items = [
      ...payments.deposits.map((item) => ({ id: item.paymentId, auctionId: item.auctionId, type: 'Tiền đặt trước', amount: item.amount, status: item.status, date: item.createdAt })),
      ...payments.settlements.map((item) => ({ id: item.settlementId, auctionId: item.auctionId, type: 'Thanh toán trúng', amount: item.amountDue, status: item.status, date: item.createdAt })),
      ...payments.refunds.map((item) => ({ id: item.refundId, auctionId: item.auctionId, type: 'Hoàn cọc', amount: item.amount, status: item.status, date: item.createdAt }))
    ];
    return items.sort((a, b) => Date.parse(b.date) - Date.parse(a.date));
  }, [payments]);

  if (!auth) return <div className="page-container"><EmptyState title="Bạn chưa đăng nhập" message="Đăng nhập để quản lý hồ sơ, bảo mật và lịch sử đấu giá." actionLabel="Đăng nhập" onAction={() => navigate('/login')} /></div>;

  const accessToken = auth.accessToken;

  async function markRead(item: NotificationItem) {
    if (item.isRead) return;
    try { const updated = await api.markNotificationRead(accessToken, item.notificationId); setNotifications((items) => items.map((value) => value.notificationId === updated.notificationId ? updated : value)); }
    catch (error) { notify('Không thể cập nhật thông báo', friendlyError(error), 'error'); }
  }

  async function paySettlement(settlementId: string) {
    if (!window.confirm('Bạn xác nhận thanh toán khoản trúng đấu giá này?')) return;
    setPayingSettlementId(settlementId);
    try {
      await api.confirmSettlement(accessToken, settlementId);
      const [updatedPayments, updatedNotifications] = await Promise.all([
        api.getPayments(accessToken),
        api.getNotifications(accessToken)
      ]);
      setPayments(updatedPayments);
      setNotifications(updatedNotifications);
      notify('Thanh toán thành công', 'Khoản thanh toán trúng đấu giá đã được xác nhận.', 'success');
    } catch (error) {
      notify('Không thể thanh toán', friendlyError(error), 'error');
    } finally {
      setPayingSettlementId(null);
    }
  }

  const navItems: Array<[Tab, string, string]> = [
    ['profile', 'Hồ sơ cá nhân', '◉'], ['security', 'Bảo mật', '⌁'], ['history', 'Lịch sử đấu giá', '▤'], ['payments', 'Thanh toán', '₫'], ['notifications', 'Thông báo', '◌'], ['devices', 'Thiết bị đăng nhập', '▣']
  ];

  return <div className="account-page"><aside className="account-sidebar"><div className="account-user"><span>{auth.fullName.charAt(0).toUpperCase()}</span><div><strong>{auth.fullName}</strong><small>{auth.email || auth.phoneNumber}</small></div></div><nav>{navItems.map(([value, label, icon]) => <button type="button" className={tab === value ? 'active' : ''} key={value} onClick={() => setTab(value)}><span>{icon}</span>{label}{value === 'notifications' && notifications.some((item) => !item.isRead) && <i>{notifications.filter((item) => !item.isRead).length}</i>}</button>)}</nav><button type="button" className="account-back" onClick={() => navigate('/auctions')}>← Quay lại đấu giá</button></aside><main className="account-content">
    {tab === 'profile' && <section><AccountHeading title="Hồ sơ cá nhân" text="Thông tin được dùng trong quá trình đăng ký và nhận thông báo." /><div className="profile-card"><div className="profile-avatar">{auth.fullName.charAt(0).toUpperCase()}</div><div className="profile-fields"><InfoBlock label="Họ và tên" value={auth.fullName} /><InfoBlock label="Email" value={auth.email || 'Chưa cập nhật'} status={auth.emailVerified ? 'Đã xác thực' : 'Chưa xác thực'} /><InfoBlock label="Số điện thoại" value={auth.phoneNumber || 'Chưa cập nhật'} status={auth.phoneVerified ? 'Đã xác thực' : 'Chưa xác thực'} /><InfoBlock label="Vai trò" value={auth.role === 'Admin' ? 'Quản trị viên' : 'Người đấu giá'} /><InfoBlock label="Phương thức đăng nhập" value={auth.authMethod || 'Local'} /></div></div><div className="account-note">Để bảo vệ tài khoản, thay đổi email hoặc số điện thoại sẽ cần xác thực OTP lại.</div></section>}
    {tab === 'security' && <section><AccountHeading title="Bảo mật tài khoản" text="Theo dõi trạng thái xác thực và thay đổi mật khẩu khi cần." /><div className="security-grid"><SecurityCard icon="✉" title="Xác thực email" status={auth.emailVerified ? 'Đã bật' : 'Chưa bật'} ok={Boolean(auth.emailVerified)} text={auth.email || 'Chưa có email'} /><SecurityCard icon="☎" title="Xác thực số điện thoại" status={auth.phoneVerified ? 'Đã bật' : 'Chưa bật'} ok={Boolean(auth.phoneVerified)} text={auth.phoneNumber || 'Chưa có số điện thoại'} /><SecurityCard icon="⌁" title="Mật khẩu" status="Được mã hóa PBKDF2" ok text="Bạn có thể đặt lại qua OTP email." action={() => navigate('/forgot-password')} actionLabel="Đổi mật khẩu" /><SecurityCard icon="◫" title="Phiên đăng nhập" status="JWT có version" ok text="Admin có thể thu hồi token khi phát hiện bất thường." /></div></section>}
    {tab === 'history' && <section><AccountHeading title="Lịch sử đấu giá" text="Tổng hợp các giao dịch liên quan đến những phiên bạn đã tham gia." />{loading ? <div className="skeleton-block" /> : history.length ? <div className="account-table"><div className="account-row head"><span>Loại</span><span>Mã phiên</span><span>Số tiền</span><span>Trạng thái</span><span>Thời gian</span></div>{history.map((item) => <div className="account-row" key={item.id}><strong>{item.type}</strong><button type="button" onClick={() => navigate(`/room/${item.auctionId}`)}>{item.auctionId.replace(/-/g, '').slice(0, 8).toUpperCase()}</button><strong>{formatMoney(item.amount)}</strong><StatusPill value={item.status} /><span>{formatDateTime(item.date)}</span></div>)}</div> : <EmptyState compact title="Chưa có lịch sử" message="Đăng ký một phiên để bắt đầu." />}</section>}
    {tab === 'payments' && <section><AccountHeading title="Thanh toán" text="Theo dõi tiền đặt trước, thanh toán trúng đấu giá và các khoản hoàn cọc." /><div className="payment-summary"><div><strong>{payments.deposits.length}</strong><span>Khoản đặt trước</span></div><div><strong>{payments.settlements.length}</strong><span>Thanh toán trúng</span></div><div><strong>{payments.refunds.length}</strong><span>Khoản hoàn cọc</span></div></div>{payments.settlements.map((item) => <div className="payment-line settlement-line" key={item.settlementId}><div><strong>Thanh toán trúng đấu giá</strong><small>Phiên {item.auctionId.replace(/-/g, '').slice(0, 8).toUpperCase()}</small><small>Giá trúng: {formatMoney(item.winningAmount)} · Đã trừ cọc: {formatMoney(item.depositDeducted)}</small></div><div><strong>{formatMoney(item.amountDue)}</strong><StatusPill value={item.status} />{item.status !== 'Paid' ? <button type="button" className="primary-action small" disabled={payingSettlementId === item.settlementId} onClick={() => void paySettlement(item.settlementId)}>{payingSettlementId === item.settlementId ? 'Đang xử lý...' : 'Thanh toán ngay'}</button> : <span className="payment-completed">✓ Đã hoàn tất</span>}</div></div>)}{payments.deposits.map((item) => <div className="payment-line" key={item.paymentId}><div><strong>Tiền đặt trước</strong><small>Phiên {item.auctionId.replace(/-/g, '').slice(0, 8).toUpperCase()}</small></div><div><strong>{formatMoney(item.amount)}</strong><StatusPill value={item.status} /></div></div>)}{payments.refunds.map((item) => <div className="payment-line" key={item.refundId}><div><strong>Hoàn tiền đặt trước</strong><small>Phiên {item.auctionId.replace(/-/g, '').slice(0, 8).toUpperCase()}</small></div><div><strong>{formatMoney(item.amount)}</strong><StatusPill value={item.status} /></div></div>)}{!payments.deposits.length && !payments.settlements.length && !payments.refunds.length && <EmptyState compact title="Chưa có thanh toán" message="Các khoản đặt trước và thanh toán sẽ xuất hiện tại đây." />}</section>}
    {tab === 'notifications' && <section><AccountHeading title="Trung tâm thông báo" text="Sự kiện đấu giá, thanh toán và kết quả được cập nhật tại đây." /><div className="notification-list">{notifications.length ? notifications.map((item) => <button type="button" className={item.isRead ? 'notification-card' : 'notification-card unread'} key={item.notificationId} onClick={() => void markRead(item)}><span>{item.isRead ? '✓' : '●'}</span><div><strong>{item.title}</strong><p>{item.message}</p><small>{formatDateTime(item.createdAt)}</small></div></button>) : <EmptyState compact title="Chưa có thông báo" message="Bạn sẽ nhận thông báo khi có hoạt động mới." />}</div></section>}
    {tab === 'devices' && <section><AccountHeading title="Thiết bị đăng nhập" text="Minh họa quản lý phiên truy cập trong hệ thống production." /><div className="device-card"><span>▣</span><div><strong>Trình duyệt hiện tại</strong><p>{navigator.userAgent.includes('Windows') ? 'Windows' : 'Thiết bị'} · {navigator.userAgent.includes('Chrome') ? 'Chrome' : 'Trình duyệt web'}</p><small>Hoạt động hiện tại · IP do gateway ghi nhận</small></div><StatusPill value="Current" /></div></section>}
  </main></div>;
}

function AccountHeading({ title, text }: { title: string; text: string }) { return <header className="account-heading"><span className="eyebrow">TÀI KHOẢN</span><h1>{title}</h1><p>{text}</p></header>; }
function InfoBlock({ label, value, status }: { label: string; value: string; status?: string }) { return <div className="info-block"><span>{label}</span><strong>{value}</strong>{status && <small className={status.startsWith('Đã') ? 'verified' : ''}>{status}</small>}</div>; }
function SecurityCard({ icon, title, status, text, ok, action, actionLabel }: { icon: string; title: string; status: string; text: string; ok: boolean; action?: () => void; actionLabel?: string }) { return <article className="security-card"><span>{icon}</span><div><h3>{title}</h3><strong className={ok ? 'security-ok' : 'security-warn'}>{status}</strong><p>{text}</p>{action && <button type="button" onClick={action}>{actionLabel}</button>}</div></article>; }
