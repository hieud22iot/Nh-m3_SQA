import { useEffect, useId, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import type { ToastMessage } from './types';

export type Navigate = (path: string) => void;
export type Notify = (title: string, message?: string, tone?: ToastMessage['tone']) => void;

export function GavelIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M14.4 3.2 20.8 9.6l-2.1 2.1-1.2-1.2-4.2 4.2 1.1 1.1-2.1 2.1-6.4-6.4L8 9.4l1.1 1.1 4.2-4.2-1.1-1.1 2.2-2ZM5.2 12.9l5.9 5.9-1.5 1.5-5.9-5.9 1.5-1.5Zm8.9 3.6 1.4 1.4-5.8 5.8-1.4-1.4 5.8-5.8Z" fill="currentColor" /></svg>;
}
export function SearchIcon() { return <svg viewBox="0 0 24 24" aria-hidden="true"><path d="m21 21-4.35-4.35m2.35-5.65a8 8 0 1 1-16 0 8 8 0 0 1 16 0Z" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" /></svg>; }
export function EyeIcon({ closed = false }: { closed?: boolean }) { return <span aria-hidden="true">{closed ? '◉' : '◎'}</span>; }

export function Brand({ navigate, compact = false }: { navigate: Navigate; compact?: boolean }) {
  return <button type="button" className={compact ? 'brand brand-compact' : 'brand'} onClick={() => navigate('/')}><span className="brand-mark"><GavelIcon /></span><span className="brand-word">BIỂN SỐ<span>VN</span></span></button>;
}

export function Field({ label, error, hint, children }: { label: string; error?: string; hint?: string; children: ReactNode }) {
  return <label className={error ? 'field field-error' : 'field'}><span>{label}</span>{children}{error && <small className="field-message error">{error}</small>}{!error && hint && <small className="field-message">{hint}</small>}</label>;
}

export function PageIntro({ eyebrow, title, description }: { eyebrow: string; title: string; description: string }) {
  return <section className="page-intro"><span className="eyebrow">{eyebrow}</span><h1>{title}</h1><p>{description}</p></section>;
}

export function StatusBadge({ status }: { status: string }) {
  const normalized = status.toLowerCase();
  const label: Record<string, string> = { draft: 'Bản nháp', registrationopen: 'Đang đăng ký', ready: 'Sắp bắt đầu', open: 'Đang đấu giá', closing: 'Đang chốt', closed: 'Đã kết thúc', completed: 'Hoàn tất', cancelled: 'Đã hủy' };
  return <span className={`status-badge status-${normalized}`}>{normalized === 'open' && <i />}{label[normalized] ?? status}</span>;
}
export function StatusPill({ value }: { value: string }) { return <span className={`status-pill ${value.toLowerCase().replace(/\s+/g, '-')}`}>{value}</span>; }
export function EmptyState({ title, message, actionLabel, onAction, compact = false }: { title: string; message: string; actionLabel?: string; onAction?: () => void; compact?: boolean }) {
  return <div className={compact ? 'empty-state compact' : 'empty-state'}><span>◇</span><h3>{title}</h3><p>{message}</p>{actionLabel && onAction && <button type="button" className="primary-action" onClick={onAction}>{actionLabel}</button>}</div>;
}
export function LoadingGrid() { return <div className="auction-grid">{[1, 2, 3].map((item) => <div className="skeleton-card" key={item}><i /><i /><i /><i /></div>)}</div>; }
export function RoomSkeleton() { return <div className="room-layout"><div className="room-main"><div className="skeleton-block tall" /><div className="skeleton-block" /></div><div className="room-sidebar"><div className="skeleton-block tall" /></div></div>; }
export function TimeBox({ value, label }: { value: number; label: string }) { return <span className="time-box"><strong>{String(value).padStart(2, '0')}</strong><small>{label}</small></span>; }
export function ProgressItem({ done, number, title, text }: { done: boolean; number: string; title: string; text: string }) { return <div className={done ? 'progress-item done' : 'progress-item'}><span>{done ? '✓' : number}</span><div><strong>{title}</strong><small>{text}</small></div></div>; }
export function InfoLine({ label, value }: { label: string; value: string }) { return <div className="info-line"><span>{label}</span><strong>{value}</strong></div>; }
export function StatCard({ label, value, icon, delta }: { label: string; value: string | number; icon: string; delta?: string }) { return <div className="stat-card"><span>{icon}</span><div><strong>{value}</strong><small>{label}</small>{delta && <em>{delta}</em>}</div></div>; }
export function MiniEmpty({ text }: { text: string }) { return <p className="mini-empty">{text}</p>; }

export function ConfirmDialog({ title, message, confirmLabel = 'Xác nhận', danger = false, reasonLabel, onConfirm, onCancel, working = false }: { title: string; message: string; confirmLabel?: string; danger?: boolean; reasonLabel?: string; onConfirm: (reason?: string) => void; onCancel: () => void; working?: boolean }) {
  const [reason, setReason] = useState('');
  const titleId = useId();
  const messageId = useId();
  const dialogRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const dialog = dialogRef.current;
    const focusable = dialog?.querySelectorAll<HTMLElement>('button, textarea, input, select, [tabindex]:not([tabindex="-1"])');
    focusable?.[0]?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onCancel();
      if (event.key !== 'Tab' || !focusable?.length) return;
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    };
    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [onCancel]);

  return <div className="modal-backdrop" role="presentation" onMouseDown={onCancel}><div className="confirm-dialog" ref={dialogRef} role="dialog" aria-modal="true" aria-labelledby={titleId} aria-describedby={messageId} onMouseDown={(event) => event.stopPropagation()}><div className={danger ? 'dialog-icon danger' : 'dialog-icon'}>{danger ? '!' : '✓'}</div><h3 id={titleId}>{title}</h3><p id={messageId}>{message}</p>{reasonLabel && <Field label={reasonLabel}><textarea value={reason} onChange={(event) => setReason(event.target.value)} rows={3} placeholder="Nhập lý do để lưu vào nhật ký..." /></Field>}<div className="modal-actions"><button type="button" className="secondary-action" onClick={onCancel}>Hủy</button><button type="button" className={danger ? 'danger-action' : 'primary-action'} disabled={working} onClick={() => onConfirm(reason.trim() || undefined)}>{working ? 'Đang xử lý...' : confirmLabel}</button></div></div></div>;
}

export function ToastStack({ items, dismiss }: { items: ToastMessage[]; dismiss: (id: string) => void }) {
  return <div className="toast-stack">{items.map((item) => <button type="button" className={`toast ${item.tone ?? 'info'}`} key={item.id} onClick={() => dismiss(item.id)}><span>{item.tone === 'success' ? '✓' : item.tone === 'error' ? '!' : item.tone === 'warning' ? '⚠' : 'i'}</span><div><strong>{item.title}</strong>{item.message && <p>{item.message}</p>}</div></button>)}</div>;
}

export function formatMoney(value: number): string { return `${Math.max(0, value || 0).toLocaleString('vi-VN')} ₫`; }
export function formatCompactMoney(value: number): string { if (value >= 1_000_000_000) return `${(value / 1_000_000_000).toFixed(1)} tỷ`; if (value >= 1_000_000) return `${(value / 1_000_000).toFixed(0)} triệu`; return formatMoney(value); }
export function formatDateTime(value?: string | null): string { if (!value) return '—'; const date = new Date(value); return Number.isNaN(date.getTime()) ? '—' : new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' }).format(date); }
export function formatDate(value?: string | null): string { if (!value) return '—'; const date = new Date(value); return Number.isNaN(date.getTime()) ? '—' : new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }).format(date); }
export function formatNumericInput(value: string): string { const digits = value.replace(/\D/g, ''); return digits ? Number(digits).toLocaleString('vi-VN') : ''; }
export function toLocalInput(date: Date): string { const pad = (value: number) => String(value).padStart(2, '0'); return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`; }
export function shortId(value: string): string { return value ? value.replace(/-/g, '').slice(0, 8).toUpperCase() : '—'; }
export function cryptoId(): string { return typeof crypto !== 'undefined' && crypto.randomUUID ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`; }

export function useCountdown(endTime?: string, offset = 0) {
  const [now, setNow] = useState(Date.now());
  useEffect(() => { const timer = window.setInterval(() => setNow(Date.now()), 250); return () => window.clearInterval(timer); }, []);
  const totalMs = endTime ? Math.max(0, Date.parse(endTime) - (now + offset)) : 0;
  const totalSeconds = Math.ceil(totalMs / 1000);
  return { totalMs, hours: Math.floor(totalSeconds / 3600), minutes: Math.floor((totalSeconds % 3600) / 60), seconds: totalSeconds % 60 };
}
