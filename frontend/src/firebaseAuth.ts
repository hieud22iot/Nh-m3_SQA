import { getApp, getApps, initializeApp } from 'firebase/app';
import type { FirebaseApp } from 'firebase/app';
import {
  browserSessionPersistence,
  connectAuthEmulator,
  getAuth,
  GoogleAuthProvider,
  RecaptchaVerifier,
  setPersistence,
  signInWithPhoneNumber,
  signInWithPopup
} from 'firebase/auth';
import type { Auth, ConfirmationResult } from 'firebase/auth';
import { api } from './api';
import type { AuthConfig, AuthSession } from './types';

let firebaseApp: FirebaseApp | null = null;
let firebaseAuth: Auth | null = null;
let phoneConfirmation: ConfirmationResult | null = null;
let recaptchaVerifier: RecaptchaVerifier | null = null;
let emulatorConnected = false;
let persistenceConfigured = false;

function cleanupRecaptchaDom(): void {
  if (typeof document === 'undefined') return;

  for (const id of ['login-recaptcha', 'register-recaptcha']) {
    document.getElementById(id)?.replaceChildren();
  }

  document.querySelectorAll<HTMLElement>('.grecaptcha-badge').forEach((element) => element.remove());

  document
    .querySelectorAll<HTMLIFrameElement>('iframe[title*="recaptcha" i], iframe[src*="/recaptcha/"]')
    .forEach((frame) => {
      const fixedWrapper = frame.closest<HTMLElement>('body > div');
      if (fixedWrapper && fixedWrapper !== document.getElementById('root')) {
        const style = window.getComputedStyle(fixedWrapper);
        if (style.position === 'fixed' || Number.parseInt(style.zIndex || '0', 10) > 1000) {
          fixedWrapper.remove();
          return;
        }
      }
      frame.remove();
    });
}

function ensureRuntimeConfig(config: AuthConfig) {
  if (!config.firebase?.enabled || !config.firebase.webConfig) {
    throw new Error('Firebase Authentication chưa được cấu hình.');
  }
  return config.firebase;
}

async function getFirebaseAuth(config: AuthConfig): Promise<Auth> {
  const runtime = ensureRuntimeConfig(config);

  if (!firebaseApp) {
    firebaseApp = getApps().length ? getApp() : initializeApp(runtime.webConfig!);
    firebaseAuth = getAuth(firebaseApp);
    firebaseAuth.languageCode = 'vi';
  }

  if (!firebaseAuth) throw new Error('Không thể khởi tạo Firebase Authentication.');

  if (runtime.useEmulator && !emulatorConnected) {
    connectAuthEmulator(firebaseAuth, runtime.emulatorUrl || 'http://127.0.0.1:9099', { disableWarnings: true });
    emulatorConnected = true;
  }

  if (!persistenceConfigured) {
    await setPersistence(firebaseAuth, browserSessionPersistence);
    persistenceConfigured = true;
  }

  return firebaseAuth;
}

export async function signInWithFirebaseGoogle(config: AuthConfig): Promise<AuthSession> {
  if (!config.firebase.googleEnabled) throw new Error('Đăng nhập Google chưa được bật trong Firebase.');

  const auth = await getFirebaseAuth(config);
  const provider = new GoogleAuthProvider();
  provider.setCustomParameters({ prompt: 'select_account' });

  const result = await signInWithPopup(auth, provider);
  const idToken = await result.user.getIdToken(true);
  return api.exchangeFirebaseToken(idToken);
}

export async function requestFirebasePhoneOtp(
  config: AuthConfig,
  rawPhoneNumber: string,
  recaptchaContainerId: string
): Promise<void> {
  if (!config.firebase.phoneEnabled) throw new Error('OTP số điện thoại chưa được bật trong Firebase.');

  const auth = await getFirebaseAuth(config);
  const phoneNumber = normalizeVietnamPhone(rawPhoneNumber);

  recaptchaVerifier?.clear();
  recaptchaVerifier = new RecaptchaVerifier(auth, recaptchaContainerId, {
    size: 'invisible',
    callback: () => undefined,
    'expired-callback': () => undefined
  });

  try {
    await recaptchaVerifier.render();
    phoneConfirmation = await signInWithPhoneNumber(auth, phoneNumber, recaptchaVerifier);
  } catch (error) {
    recaptchaVerifier.clear();
    recaptchaVerifier = null;
    throw error;
  }
}

export async function confirmFirebasePhoneOtp(
  code: string,
  fullName?: string,
  email?: string
): Promise<AuthSession> {
  if (!phoneConfirmation) throw new Error('Bạn chưa yêu cầu gửi mã OTP.');
  if (!/^\d{6}$/.test(code)) throw new Error('Mã OTP phải gồm đúng 6 chữ số.');

  const result = await phoneConfirmation.confirm(code);
  const idToken = await result.user.getIdToken(true);

  phoneConfirmation = null;
  recaptchaVerifier?.clear();
  recaptchaVerifier = null;

  return api.exchangeFirebaseToken(idToken, fullName, email);
}


export async function confirmFirebasePhoneOtpToken(code: string): Promise<string> {
  if (!phoneConfirmation) throw new Error('Bạn chưa yêu cầu gửi mã OTP.');
  if (!/^\d{6}$/.test(code)) throw new Error('Mã OTP phải gồm đúng 6 chữ số.');

  const result = await phoneConfirmation.confirm(code);
  const idToken = await result.user.getIdToken(true);
  phoneConfirmation = null;
  recaptchaVerifier?.clear();
  recaptchaVerifier = null;
  return idToken;
}

export function resetFirebasePhoneOtp(): void {
  phoneConfirmation = null;
  recaptchaVerifier?.clear();
  recaptchaVerifier = null;
  cleanupRecaptchaDom();
}

export function normalizeVietnamPhone(rawPhone: string): string {
  const phone = rawPhone.trim().replace(/[\s.-]/g, '');
  if (/^\+84\d{9,10}$/.test(phone)) return phone;
  if (/^84\d{9,10}$/.test(phone)) return `+${phone}`;
  if (/^0\d{9,10}$/.test(phone)) return `+84${phone.slice(1)}`;
  throw new Error('Số điện thoại không hợp lệ. Ví dụ: 0901234567.');
}
