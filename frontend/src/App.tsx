import { useEffect, useState } from 'react';
import { api, ApiError, friendlyError } from './api';
import type { Auction, AuthSession, Dashboard, ToastMessage } from './types';
import { ToastStack } from './shared';
import { resetFirebasePhoneOtp } from './firebaseAuth';
import { PublicHeader, PublicFooter, HomePage, AuctionsPage, ResultsPage, GuidePage } from './pages/PublicPages';
import { RoomPage } from './pages/RoomPage';
import { LoginPage, RegisterPage, ForgotPasswordPage } from './pages/AuthPages';
import { AccountPage } from './pages/AccountPage';
import { AdminPage } from './pages/AdminPage';
import './styles.css';

type RouteName = 'home' | 'auctions' | 'room' | 'results' | 'guide' | 'login' | 'register' | 'forgot-password' | 'account' | 'admin' | 'not-found';

const AUTH_KEY = 'biensovn.auth';
const emptyDashboard: Dashboard = {
  totalAuctions: 0,
  openAuctions: 0,
  closedAuctions: 0,
  totalBids: 0,
  totalWinningValue: 0,
  actualRevenue: 0,
  auctions: []
};

export default function App() {
  const [location, setLocation] = useState(() => `${window.location.pathname}${window.location.search}`);
  const [auth, setAuth] = useState<AuthSession | null>(() => readAuth());
  const [auctions, setAuctions] = useState<Auction[]>([]);
  const [dashboard, setDashboard] = useState<Dashboard>(emptyDashboard);
  const [loading, setLoading] = useState(true);
  const [dataError, setDataError] = useState('');
  const [toasts, setToasts] = useState<ToastMessage[]>([]);

  const route = resolveRoute(window.location.pathname);
  const roomId = extractRoomId(window.location.pathname);
  const isStandaloneRoute = route === 'login' || route === 'register' || route === 'forgot-password' || route === 'admin';

  useEffect(() => {
    const onPopState = () => setLocation(`${window.location.pathname}${window.location.search}`);
    window.addEventListener('popstate', onPopState);
    return () => window.removeEventListener('popstate', onPopState);
  }, []);

  useEffect(() => {
    void refreshData();
    const timer = window.setInterval(() => void refreshData(false), 20_000);
    return () => window.clearInterval(timer);
  }, []);

  useEffect(() => {
    if (route !== 'login' && route !== 'register') resetFirebasePhoneOtp();
  }, [route]);

  useEffect(() => {
    if (!auth || (route !== 'login' && route !== 'register')) return;
    navigate(getSafeReturnTo() ?? (auth.role === 'Admin' ? '/admin' : '/auctions'));
  }, [auth?.accessToken, auth?.role, route]);

  useEffect(() => {
    if (!auth?.accessToken) return;
    let cancelled = false;
    api.getMe(auth.accessToken)
      .then((me) => {
        if (cancelled) return;
        const next = { ...auth, ...me };
        const persistent = Boolean(localStorage.getItem(AUTH_KEY));
        saveAuth(next, persistent);
      })
      .catch((error) => {
        if (cancelled) return;
        if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
          logout(false);
          return;
        }
        notify('Chưa xác minh lại được phiên đăng nhập', friendlyError(error), 'warning');
      });
    return () => { cancelled = true; };
    // Only revalidate when the access token itself changes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [auth?.accessToken]);

  function navigate(path: string) {
    if (`${window.location.pathname}${window.location.search}` === path) return;
    window.history.pushState({}, '', path);
    setLocation(path);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  function saveAuth(next: AuthSession | null, remember = true) {
    setAuth(next);
    localStorage.removeItem(AUTH_KEY);
    sessionStorage.removeItem(AUTH_KEY);
    if (next) (remember ? localStorage : sessionStorage).setItem(AUTH_KEY, JSON.stringify(next));
  }

  function logout(showToast = true) {
    saveAuth(null);
    if (showToast) notify('Đã đăng xuất', 'Hẹn gặp lại bạn tại phiên đấu giá tiếp theo.', 'success');
    navigate('/');
  }

  async function refreshData(showLoading = true) {
    if (showLoading) setLoading(true);
    const [listResult, reportResult] = await Promise.allSettled([api.listAuctions(), api.getDashboard()]);
    if (listResult.status === 'fulfilled') setAuctions(listResult.value);
    if (reportResult.status === 'fulfilled') setDashboard(reportResult.value);
    const failures = [listResult, reportResult].filter((result) => result.status === 'rejected') as PromiseRejectedResult[];
    if (failures.length) {
      const message = failures.map((failure) => friendlyError(failure.reason)).join(' ');
      setDataError(message);
      if (showLoading) notify('Không thể tải đủ dữ liệu', message, 'error');
    } else {
      setDataError('');
    }
    if (showLoading) setLoading(false);
  }

  function notify(title: string, message?: string, tone: ToastMessage['tone'] = 'info') {
    const id = `${Date.now()}-${Math.random().toString(16).slice(2)}`;
    setToasts((items) => [...items, { id, title, message, tone }]);
    window.setTimeout(() => setToasts((items) => items.filter((item) => item.id !== id)), 4500);
  }

  function dismissToast(id: string) {
    setToasts((items) => items.filter((item) => item.id !== id));
  }

  const page = (() => {
    switch (route) {
      case 'home': return <HomePage auth={auth} auctions={auctions} dashboard={dashboard} navigate={navigate} />;
      case 'auctions': return <AuctionsPage auctions={auctions} loading={loading} navigate={navigate} />;
      case 'room': return <RoomPage auctionId={roomId} auth={auth} navigate={navigate} notify={notify} />;
      case 'results': return <ResultsPage auctions={auctions} navigate={navigate} />;
      case 'guide': return <GuidePage auth={auth} navigate={navigate} />;
      case 'login': return <LoginPage setAuth={saveAuth} navigate={navigate} notify={notify} />;
      case 'register': return <RegisterPage setAuth={saveAuth} navigate={navigate} notify={notify} />;
      case 'forgot-password': return <ForgotPasswordPage navigate={navigate} notify={notify} />;
      case 'account': return <AccountPage auth={auth} navigate={navigate} notify={notify} />;
      case 'admin': return <AdminPage auth={auth} auctions={auctions} dashboard={dashboard} refresh={refreshData} navigate={navigate} notify={notify} />;
      default: return <NotFound navigate={navigate} />;
    }
  })();

  return (
    <div className={isStandaloneRoute ? 'app-shell standalone' : 'app-shell'} data-location={location}>
      {!isStandaloneRoute && <PublicHeader auth={auth} route={route} navigate={navigate} logout={() => logout()} />}
      <main className={isStandaloneRoute ? 'main-content standalone-content' : 'main-content'}>
        {!isStandaloneRoute && dataError && <div className="data-alert" role="status"><strong>Dữ liệu chưa đồng bộ đầy đủ</strong><span>{dataError}</span><button type="button" onClick={() => void refreshData()}>Thử lại</button></div>}
        {page}
      </main>
      {!isStandaloneRoute && <PublicFooter navigate={navigate} />}
      <ToastStack items={toasts} dismiss={dismissToast} />
    </div>
  );
}

function getSafeReturnTo(): string | null {
  const value = new URLSearchParams(window.location.search).get('returnTo');
  if (!value || !value.startsWith('/') || value.startsWith('//')) return null;
  if (/^\/(login|register|forgot-password)(?:[/?#]|$)/.test(value)) return null;
  return value;
}

function NotFound({ navigate }: { navigate: (path: string) => void }) {
  return <section className="not-found page-container"><span>404</span><h1>Không tìm thấy trang</h1><p>Đường dẫn bạn truy cập không tồn tại hoặc đã được thay đổi.</p><button type="button" className="primary-action" onClick={() => navigate('/')}>Về trang chủ</button></section>;
}

function resolveRoute(pathname: string): RouteName {
  if (pathname === '/') return 'home';
  if (pathname === '/auctions') return 'auctions';
  if (pathname.startsWith('/room/')) return 'room';
  if (pathname === '/results') return 'results';
  if (pathname === '/guide') return 'guide';
  if (pathname === '/login') return 'login';
  if (pathname === '/register') return 'register';
  if (pathname === '/forgot-password') return 'forgot-password';
  if (pathname === '/account') return 'account';
  if (pathname === '/admin') return 'admin';
  return 'not-found';
}

function extractRoomId(pathname: string): string | null {
  const match = pathname.match(/^\/room\/([^/]+)$/);
  return match ? decodeURIComponent(match[1]) : null;
}

function readAuth(): AuthSession | null {
  try {
    const raw = localStorage.getItem(AUTH_KEY) ?? sessionStorage.getItem(AUTH_KEY);
    return raw ? JSON.parse(raw) as AuthSession : null;
  } catch {
    localStorage.removeItem(AUTH_KEY);
    sessionStorage.removeItem(AUTH_KEY);
    return null;
  }
}
