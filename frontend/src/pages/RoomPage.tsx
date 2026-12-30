import { useEffect, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { api, ApiError, friendlyError } from '../api';
import { formatPlateNumber } from '../plate';
import { AuctionRealtimeClient } from '../realtime';
import type { RealtimeStatus } from '../realtime';
import type { Auction, AuthSession, BidHistoryItem, BidState, Eligibility, Registration } from '../types';
import { cryptoId, EmptyState, formatDateTime, formatMoney, formatNumericInput, InfoLine, ProgressItem, RoomSkeleton, StatusBadge, TimeBox, useCountdown } from '../shared';
import type { Navigate, Notify } from '../shared';

export function RoomPage({ auctionId, auth, navigate, notify }: { auctionId: string | null; auth: AuthSession | null; navigate: (path: string) => void; notify: Notify }) {
  const [auction, setAuction] = useState<Auction | null>(null);
  const [state, setState] = useState<BidState | null>(null);
  const [history, setHistory] = useState<BidHistoryItem[]>([]);
  const [registration, setRegistration] = useState<Registration | null>(null);
  const [eligibility, setEligibility] = useState<Eligibility | null>(null);
  const [bidAmount, setBidAmount] = useState('');
  const [working, setWorking] = useState(false);
  const [loading, setLoading] = useState(true);
  const [extensionNotice, setExtensionNotice] = useState('');
  const [serverOffset, setServerOffset] = useState(0);
  const [realtimeStatus, setRealtimeStatus] = useState<RealtimeStatus>('connecting');
  const realtimeRef = useRef<AuctionRealtimeClient | null>(null);
  const bidDirtyRef = useRef(false);

  const remaining = useCountdown(state?.currentEndTime, serverOffset);
  const minimum = state?.currentHighestBid ? state.currentHighestBid + state.stepPrice : state?.startingPrice ?? auction?.startingPrice ?? 0;
  const isOpen = state?.status === 'Open' && remaining.totalMs > 0 && Date.now() + serverOffset >= Date.parse(state.startTime);
  const canBid = Boolean(auth && eligibility?.eligible && isOpen);
  const suggestedBid = (bidState: BidState) => String(bidState.currentHighestBid ? bidState.currentHighestBid + bidState.stepPrice : bidState.startingPrice);
  const loginPath = auctionId ? `/login?returnTo=${encodeURIComponent(`/room/${auctionId}`)}` : '/login';

  async function load(showLoading = false) {
    if (!auctionId) return;
    if (showLoading) setLoading(true);
    try {
      const [auctionData, bidState, bidHistory] = await Promise.all([
        api.getAuction(auctionId),
        api.getBidState(auctionId).catch(() => null),
        api.getBidHistory(auctionId)
      ]);
      setAuction(auctionData);
      setHistory(bidHistory);
      if (bidState) {
        setState(bidState);
        setServerOffset(Date.parse(bidState.serverTime) - Date.now());
        if (!bidDirtyRef.current) setBidAmount(suggestedBid(bidState));
      }
      if (auth) {
        const [reg, eligible] = await Promise.all([
          api.getRegistration(auth.accessToken, auctionId).catch((error) => error instanceof ApiError && error.status === 404 ? null : Promise.reject(error)),
          api.getEligibility(auth.accessToken, auctionId).catch(() => null)
        ]);
        setRegistration(reg);
        setEligibility(eligible);
      } else {
        setRegistration(null);
        setEligibility(null);
      }
    } catch (error) {
      notify('Không thể tải phòng đấu giá', friendlyError(error), 'error');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    bidDirtyRef.current = false;
    setBidAmount('');
    void load(true);
    const timer = window.setInterval(() => void load(false), 10_000);
    return () => window.clearInterval(timer);
  }, [auctionId, auth?.accessToken]);

  useEffect(() => {
    if (!auctionId) return;
    const client = new AuctionRealtimeClient(auth?.accessToken);
    realtimeRef.current = client;
    setRealtimeStatus('connecting');
    const offStatus = client.onStatus(setRealtimeStatus);
    const offBid = client.on('HighestBidChanged', (payload) => {
      const amount = Number(payload.amount ?? 0);
      const currentEndTime = String(payload.currentEndTime ?? '');
      const extensionCount = Number(payload.extensionCount ?? 0);
      setState((current) => current ? { ...current, currentHighestBid: amount, currentEndTime: currentEndTime || current.currentEndTime, extensionCount, currentBidderCode: String(payload.bidderCode ?? '') } : current);
      setHistory((items) => [{
        bidId: String(payload.bidId ?? cryptoId()),
        auctionId,
        bidderCode: String(payload.bidderCode ?? 'NĐG-******'),
        amount,
        bidTime: String(payload.serverTime ?? new Date().toISOString())
      }, ...items.filter((item) => item.bidId !== payload.bidId)].slice(0, 30));
    });
    const offExtended = client.on('AuctionExtended', (payload) => {
      const newEndTime = String(payload.newEndTime ?? '');
      const extensionCount = Number(payload.extensionCount ?? 0);
      setState((current) => current ? { ...current, currentEndTime: newEndTime || current.currentEndTime, extensionCount } : current);
      setExtensionNotice(`Phiên vừa được gia hạn thêm 30 giây (lần ${extensionCount}).`);
      window.setTimeout(() => setExtensionNotice(''), 6000);
    });
    const offClosed = client.on('AuctionClosed', (payload) => {
      setState((current) => current ? { ...current, status: 'Closed', closedAt: String(payload.closedAt ?? new Date().toISOString()) } : current);
      notify('Phiên đấu giá đã kết thúc', 'Hệ thống đang xác định kết quả cuối cùng.', 'info');
    });
    void client.start(auctionId);
    return () => { offStatus(); offBid(); offExtended(); offClosed(); client.stop(); realtimeRef.current = null; };
  }, [auctionId, auth?.accessToken]);

  async function register() {
    if (!auth) return navigate(loginPath);
    if (!auctionId) return;
    setWorking(true);
    try {
      const result = await api.registerAuction(auth.accessToken, auctionId);
      setRegistration(result);
      notify('Đăng ký thành công', 'Hãy xác nhận tiền đặt trước để đủ điều kiện trả giá.', 'success');
    } catch (error) {
      notify('Không thể đăng ký', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }

  async function confirmDeposit() {
    if (!auth || !auctionId) return;
    setWorking(true);
    try {
      await api.confirmDeposit(auth.accessToken, auctionId);
      notify('Đã xác nhận tiền đặt trước', 'Dữ liệu đủ điều kiện sẽ được đồng bộ trong vài giây.', 'success');
      setEligibility((current) => ({ ...current, auctionId, eligible: true, depositStatus: 'Paid', eligibleAt: new Date().toISOString() }));
      setRegistration((current) => current ? { ...current, status: 'Eligible', eligibleAt: new Date().toISOString() } : current);
      window.setTimeout(() => void load(false), 1600);
    } catch (error) {
      notify('Không thể xác nhận', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }

  async function placeBid(event: FormEvent) {
    event.preventDefault();
    if (!auth || !auctionId) return navigate(loginPath);
    const amount = Number(bidAmount.replace(/[^0-9]/g, ''));
    if (!Number.isFinite(amount) || amount < minimum) {
      notify('Mức giá chưa hợp lệ', `Giá tối thiểu hiện tại là ${formatMoney(minimum)}.`, 'warning');
      return;
    }
    setWorking(true);
    try {
      const response = await api.placeBid(auth.accessToken, auctionId, amount);
      setState((current) => current ? { ...current, currentHighestBid: response.currentHighestBid, currentEndTime: response.currentEndTime, extensionCount: response.extensionCount } : current);
      bidDirtyRef.current = false;
      setBidAmount(String(response.currentHighestBid + (state?.stepPrice ?? auction?.stepPrice ?? 0)));
      notify('Đặt giá thành công', response.extended ? 'Phiên đã tự động gia hạn thêm 30 giây.' : `Mức giá ${formatMoney(amount)} đã được ghi nhận.`, 'success');
      void load(false);
    } catch (error) {
      notify('Đặt giá không thành công', friendlyError(error), 'error');
      void load(false);
    } finally {
      setWorking(false);
    }
  }

  if (!auctionId) return <div className="page-container"><EmptyState title="Chưa chọn phiên đấu giá" message="Hãy chọn một biển số trong danh sách." actionLabel="Xem danh sách" onAction={() => navigate('/auctions')} /></div>;
  if (loading) return <div className="page-container"><RoomSkeleton /></div>;
  if (!auction) return <div className="page-container"><EmptyState title="Không tìm thấy phiên" message="Phiên đấu giá không tồn tại hoặc chưa được đồng bộ." /></div>;

  return (
    <div className="room-page">
      <div className="room-banner">
        <div className="page-container room-banner-inner">
          <div><StatusBadge status={state?.status ?? auction.status} /><h1>Phòng đấu giá trực tuyến</h1><p>Mọi thời gian và mức giá hợp lệ được quyết định bởi máy chủ.</p></div>
          <div className={`live-indicator ${realtimeStatus}`}><span /> {realtimeStatusLabel(realtimeStatus)}</div>
        </div>
      </div>

      <div className="page-container room-layout">
        <section className="room-main">
          {extensionNotice && <div className="extension-alert">⏱ {extensionNotice}</div>}
          <div className="auction-identity card-panel">
            <div className="large-plate"><span>VIỆT NAM</span><strong>{formatPlateNumber(auction.plateNumber)}</strong></div>
            <div>
              <p className="muted-label">{auction.vehicleType} · Mã tỉnh {auction.provinceCode}</p>
              <h2>{auction.description || `Đấu giá biển số ${formatPlateNumber(auction.plateNumber)}`}</h2>
              <div className="tag-row"><span>Gia hạn cuối phiên: 30 giây</span><span>Bước giá: {formatMoney(auction.stepPrice)}</span><span>{auction.participantCount} người đăng ký</span></div>
            </div>
          </div>

          <div className="bid-stage card-panel">
            <div className="current-price">
              <small>GIÁ CAO NHẤT HIỆN TẠI</small>
              <strong>{formatMoney(state?.currentHighestBid ?? auction.startingPrice)}</strong>
              <span>{state?.currentBidderCode ? `Người dẫn đầu: ${state.currentBidderCode}` : 'Chưa có lượt trả giá'}</span>
            </div>
            <div className={remaining.totalMs <= 30_000 && isOpen ? 'countdown danger' : 'countdown'}>
              <small>THỜI GIAN CÒN LẠI</small>
              <div><TimeBox value={remaining.hours} label="GIỜ" /><b>:</b><TimeBox value={remaining.minutes} label="PHÚT" /><b>:</b><TimeBox value={remaining.seconds} label="GIÂY" /></div>
              <span>Đã gia hạn {state?.extensionCount ?? auction.extensionCount} lần</span>
            </div>
          </div>

          <div className="card-panel bid-history-panel">
            <div className="panel-heading"><div><h3>Lịch sử trả giá</h3><p>Danh tính được mã hóa để đảm bảo riêng tư.</p></div><button type="button" className="text-button" onClick={() => void load(false)}>Làm mới</button></div>
            {history.length ? <div className="bid-list">{history.map((bid, index) => (
              <div className="bid-row" key={bid.bidId}>
                <span className={index === 0 ? 'bid-rank top' : 'bid-rank'}>{index + 1}</span>
                <div><strong>{bid.bidderCode || 'Cá nhân'}</strong><small>{formatDateTime(bid.bidTime)}</small></div>
                <strong className="bid-money">{formatMoney(bid.amount)}</strong>
              </div>
            ))}</div> : <EmptyState title="Chưa có lượt trả giá" message="Hãy là người đầu tiên đưa ra mức giá hợp lệ." compact />}
          </div>
        </section>

        <aside className="room-sidebar">
          <div className="card-panel participation-card">
            <h3>Tham gia đấu giá</h3>
            {!auth ? (
              <><p>Đăng nhập để đăng ký, xác nhận tiền đặt trước và gửi mức giá.</p><button className="primary-action full" type="button" onClick={() => navigate(loginPath)}>Đăng nhập để tham gia</button></>
            ) : (
              <>
                <ProgressItem done={Boolean(registration)} number="1" title="Đăng ký phiên" text={registration ? 'Đã đăng ký thành công' : 'Chưa đăng ký'} />
                <ProgressItem done={Boolean(eligibility?.eligible)} number="2" title="Tiền đặt trước" text={eligibility?.eligible ? 'Đã xác nhận' : formatMoney(auction.depositAmount)} />
                <ProgressItem done={canBid} number="3" title="Quyền trả giá" text={canBid ? 'Đang sẵn sàng' : 'Chờ đủ điều kiện'} />

                {!registration && <button disabled={working} className="primary-action full" type="button" onClick={register}>Đăng ký phiên</button>}
                {registration && !eligibility?.eligible && <button disabled={working} className="primary-action full" type="button" onClick={confirmDeposit}>Xác nhận đặt trước</button>}

                <form className="bid-form" onSubmit={placeBid}>
                  <label>Mức giá của bạn</label>
                  <div className="money-input"><input value={formatNumericInput(bidAmount)} onChange={(event) => { bidDirtyRef.current = true; setBidAmount(event.target.value.replace(/\D/g, '')); }} inputMode="numeric" /><span>VNĐ</span></div>
                  <small>Tối thiểu: {formatMoney(minimum)}</small>
                  <div className="quick-bids">
                    {[1, 2, 3].map((times) => <button type="button" key={times} onClick={() => { bidDirtyRef.current = true; setBidAmount(String(minimum + (times - 1) * (state?.stepPrice ?? auction.stepPrice))); }}>+{times} bước</button>)}
                  </div>
                  <button disabled={!canBid || working} className="bid-submit" type="submit">{working ? 'ĐANG XỬ LÝ...' : 'XÁC NHẬN TRẢ GIÁ'}</button>
                </form>
                {!isOpen && <p className="inline-note">Phiên hiện chưa mở hoặc đã kết thúc.</p>}
              </>
            )}
          </div>

          <div className="card-panel rules-card">
            <h3>Thông tin phiên</h3>
            <InfoLine label="Giá khởi điểm" value={formatMoney(auction.startingPrice)} />
            <InfoLine label="Bước giá" value={formatMoney(auction.stepPrice)} />
            <InfoLine label="Tiền đặt trước" value={formatMoney(auction.depositAmount)} />
            <InfoLine label="Bắt đầu" value={formatDateTime(auction.startTime)} />
            <InfoLine label="Kết thúc hiện tại" value={formatDateTime(state?.currentEndTime ?? auction.currentEndTime)} />
            <p className="rule-note">Một bid hợp lệ trong 30 giây cuối sẽ đặt lại thời gian kết thúc thành thời điểm nhận bid + 30 giây.</p>
          </div>
        </aside>
      </div>
    </div>
  );
}

function realtimeStatusLabel(status: RealtimeStatus): string {
  if (status === 'connected') return 'Kết nối trực tiếp';
  if (status === 'reconnecting') return 'Đang kết nối lại';
  if (status === 'connecting') return 'Đang kết nối';
  return 'Mất kết nối realtime';
}
