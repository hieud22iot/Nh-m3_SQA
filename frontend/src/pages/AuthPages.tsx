import { useEffect, useMemo, useRef, useState } from 'react';
import type { FormEvent } from 'react';
import { api, friendlyError } from '../api';
import { confirmFirebasePhoneOtp, confirmFirebasePhoneOtpToken, requestFirebasePhoneOtp, resetFirebasePhoneOtp, signInWithFirebaseGoogle } from '../firebaseAuth';
import type { AuthConfig, AuthSession, RegistrationStartResult } from '../types';
import { Brand, EyeIcon, Field } from '../shared';
import type { Navigate, Notify } from '../shared';

type AuthProps = { setAuth: (auth: AuthSession, remember?: boolean) => void; navigate: Navigate; notify: Notify };

const FALLBACK_AUTH_CONFIG: AuthConfig = {
  firebase: { enabled: false, googleEnabled: false, phoneEnabled: false, useEmulator: false, emulatorUrl: '', webConfig: null },
  googleEnabled: false,
  googleClientId: '',
  phoneOtpEnabled: false,
  phoneOtpMode: 'Firebase',
  demoOtpVisible: false
};

type AuthConfigStatus = 'loading' | 'ready' | 'fallback';

function useAuthRuntimeConfig() {
  const [config, setConfig] = useState<AuthConfig>(FALLBACK_AUTH_CONFIG);
  const [status, setStatus] = useState<AuthConfigStatus>('loading');
  const [error, setError] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let cancelled = false;
    setStatus('loading');
    setError(null);
    api.getAuthConfig()
      .then((value) => { if (!cancelled) { setConfig(value); setStatus('ready'); } })
      .catch((reason) => { if (!cancelled) { setConfig(FALLBACK_AUTH_CONFIG); setError(friendlyError(reason)); setStatus('fallback'); } });
    return () => { cancelled = true; };
  }, [attempt]);

  return { config, status, error, retry: () => setAttempt((value) => value + 1) };
}

function isValidVietnamPhone(value: string) {
  return /^(\+84|84|0)\d{9,10}$/.test(value.replace(/[\s.-]/g, ''));
}

export function LoginPage({ setAuth, navigate, notify }: AuthProps) {
  const { config, status: configStatus, error: configError, retry: retryConfig } = useAuthRuntimeConfig();
  const [method, setMethod] = useState<'password' | 'phone'>('password');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [remember, setRemember] = useState(true);
  const [phone, setPhone] = useState('');
  const [phoneCode, setPhoneCode] = useState('');
  const [otpSent, setOtpSent] = useState(false);
  const [demoPhoneCode, setDemoPhoneCode] = useState('');
  const [working, setWorking] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});

  const useFirebasePhone =
    config.phoneOtpMode === 'Firebase' &&
    config.firebase.enabled &&
    config.firebase.phoneEnabled;

  useEffect(() => () => resetFirebasePhoneOtp(), []);

  const returnTo = getSafeReturnTo();
  const complete = (session: AuthSession, title: string, persist = true) => { resetFirebasePhoneOtp(); setAuth(session, persist); notify(title, `Xin chào ${session.fullName}.`, 'success'); navigate(returnTo ?? (session.role === 'Admin' ? '/admin' : '/auctions')); };

  async function submitPassword(event: FormEvent) {
    event.preventDefault();
    const nextErrors: Record<string, string> = {};
    if (!email.includes('@')) nextErrors.email = 'Email chưa đúng định dạng.';
    if (password.length < 8) nextErrors.password = 'Mật khẩu cần ít nhất 8 ký tự.';
    setErrors(nextErrors);
    if (Object.keys(nextErrors).length) return;
    setWorking(true);
    try { complete(await api.login(email, password), 'Đăng nhập thành công', remember); }
    catch (error) { notify('Không thể đăng nhập', friendlyError(error), 'error'); }
    finally { setWorking(false); }
  }

  async function sendPhoneOtp() {
    const normalized = phone.trim();
    if (!isValidVietnamPhone(normalized)) {
      setErrors((current) => ({ ...current, phone: 'Số điện thoại Việt Nam chưa hợp lệ.' }));
      return;
    }
    if (!config.phoneOtpEnabled && !useFirebasePhone) {
      notify('OTP điện thoại chưa sẵn sàng', 'Hãy bật PhoneOtp hoặc Firebase Phone Auth trong AuthService.', 'warning');
      return;
    }
    setErrors((current) => ({ ...current, phone: '' }));
    setWorking(true);
    try {
      if (useFirebasePhone) {
        resetFirebasePhoneOtp();
        await requestFirebasePhoneOtp(config, phone, 'login-recaptcha');
      } else {
        const result = await api.requestPhoneOtp(phone);
        setDemoPhoneCode(result.demoCode ?? '');
      }
      setOtpSent(true);
      notify('Đã gửi mã OTP', 'Vui lòng kiểm tra tin nhắn SMS.', 'success');
    } catch (error) { notify('Không gửi được OTP', friendlyError(error), 'error'); }
    finally { setWorking(false); }
  }

  async function submitPhone(event: FormEvent) {
    event.preventDefault();
    if (!isValidVietnamPhone(phone)) {
      setErrors((current) => ({ ...current, phone: 'Số điện thoại Việt Nam chưa hợp lệ.' }));
      return;
    }
    setWorking(true);
    try {
      const session = useFirebasePhone
        ? await confirmFirebasePhoneOtp(phoneCode)
        : await api.verifyPhoneOtp(phone, phoneCode);
      complete(session, 'Xác thực số điện thoại thành công');
    } catch (error) { notify('OTP không hợp lệ', friendlyError(error), 'error'); }
    finally { setWorking(false); }
  }

  async function googleLogin() {
    if (!config.firebase.enabled || !config.firebase.googleEnabled) {
      notify('Google Sign-In chưa sẵn sàng', 'Kiểm tra cấu hình Firebase trong AuthService.', 'warning');
      return;
    }
    setWorking(true);
    try { complete(await signInWithFirebaseGoogle(config), 'Đăng nhập Google thành công'); }
    catch (error) { notify('Không thể đăng nhập Google', friendlyError(error), 'error'); }
    finally { setWorking(false); }
  }

  return <AuthShell navigate={navigate} title="Đăng nhập tài khoản" subtitle="Quản lý hồ sơ, tham gia đấu giá và theo dõi kết quả trên một nền tảng an toàn.">
    <AuthRuntimeNotice status={configStatus} error={configError} onRetry={retryConfig} />
    <div className="auth-method-tabs modern"><button type="button" className={method === 'password' ? 'active' : ''} onClick={() => { resetFirebasePhoneOtp(); setOtpSent(false); setPhoneCode(''); setDemoPhoneCode(''); setMethod('password'); setErrors({}); }}>Email & mật khẩu</button><button type="button" className={method === 'phone' ? 'active' : ''} onClick={() => { setMethod('phone'); setErrors({}); }}>OTP điện thoại</button></div>
    {method === 'password' ? <form className="modern-form" onSubmit={submitPassword}>
      <Field label="Email" error={errors.email}><input autoComplete="email" value={email} onChange={(event) => setEmail(event.target.value)} type="email" placeholder="ban@vidu.vn" /></Field>
      <Field label="Mật khẩu" error={errors.password}><div className="password-input"><input autoComplete="current-password" value={password} onChange={(event) => setPassword(event.target.value)} type={showPassword ? 'text' : 'password'} placeholder="Nhập mật khẩu" /><button type="button" onClick={() => setShowPassword((value) => !value)} aria-label="Hiện hoặc ẩn mật khẩu"><EyeIcon closed={showPassword} /></button></div></Field>
      <div className="form-between"><label className="check-line"><input type="checkbox" checked={remember} onChange={(event) => setRemember(event.target.checked)} /> Ghi nhớ đăng nhập</label><button type="button" className="text-link" onClick={() => navigate(withReturnTo('/forgot-password'))}>Quên mật khẩu?</button></div>
      <button className="auth-submit" disabled={working} type="submit">{working ? 'ĐANG XỬ LÝ...' : 'ĐĂNG NHẬP'}</button>
    </form> : <form className="modern-form" onSubmit={submitPhone}>
      <Field label="Số điện thoại" error={errors.phone}><input type="tel" inputMode="tel" autoComplete="tel" value={phone} onChange={(event) => { setPhone(event.target.value); if (errors.phone) setErrors((current) => ({ ...current, phone: '' })); }} placeholder="0901 234 567" /></Field>
      {useFirebasePhone && <div id="login-recaptcha" className="firebase-recaptcha" />}
      {!otpSent ? <button className="auth-submit" type="button" disabled={working || !phone.trim()} onClick={sendPhoneOtp}>{working ? 'ĐANG GỬI...' : 'GỬI MÃ OTP'}</button> : <><OtpInput label="Mã OTP SMS" value={phoneCode} onChange={setPhoneCode} />{config.demoOtpVisible && demoPhoneCode && <DemoOtpBox label="OTP điện thoại dùng cho chế độ demo" code={demoPhoneCode} onUse={() => setPhoneCode(demoPhoneCode)} />}<button className="auth-submit" disabled={working || phoneCode.length !== 6} type="submit">{working ? 'ĐANG XÁC MINH...' : 'XÁC NHẬN OTP'}</button><button className="otp-resend" type="button" disabled={working} onClick={sendPhoneOtp}>Gửi lại mã</button></>}
    </form>}
    {config?.firebase?.googleEnabled && <><div className="auth-divider"><span>HOẶC</span></div><button className="google-login-button" type="button" disabled={working} onClick={googleLogin}><span className="google-g">G</span> Tiếp tục với Google</button></>}
    <div className="auth-switch">Chưa có tài khoản? <button type="button" onClick={() => navigate(withReturnTo('/register'))}>Đăng ký ngay</button></div>
  </AuthShell>;
}

export function RegisterPage({ setAuth, navigate, notify }: AuthProps) {
  const { config, status: configStatus, error: configError, retry: retryConfig } = useAuthRuntimeConfig();
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [form, setForm] = useState({ fullName: '', email: '', phone: '', password: '', confirmPassword: '', acceptedTerms: false });
  const [showPassword, setShowPassword] = useState(false);
  const [registration, setRegistration] = useState<RegistrationStartResult | null>(null);
  const [emailCode, setEmailCode] = useState('');
  const [phoneCode, setPhoneCode] = useState('');
  const [working, setWorking] = useState(false);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [secondsLeft, setSecondsLeft] = useState(0);
  const [cooldown, setCooldown] = useState(0);
  const [firebasePhoneOtpReady, setFirebasePhoneOtpReady] = useState(false);
  const [demoEmailCode, setDemoEmailCode] = useState('');
  const [demoPhoneCode, setDemoPhoneCode] = useState('');
  const [completedSession, setCompletedSession] = useState<AuthSession | null>(null);

  useEffect(() => () => resetFirebasePhoneOtp(), []);
  useEffect(() => { if (step !== 2) return; const timer = window.setInterval(() => { setSecondsLeft((value) => Math.max(0, value - 1)); setCooldown((value) => Math.max(0, value - 1)); }, 1000); return () => window.clearInterval(timer); }, [step]);

  const strength = useMemo(() => passwordStrength(form.password), [form.password]);
  const useFirebasePhone =
    config.phoneOtpMode === 'Firebase' &&
    config.firebase.enabled &&
    config.firebase.phoneEnabled;
  const provider: 'Firebase' | 'Server' = useFirebasePhone ? 'Firebase' : 'Server';
  const returnTo = getSafeReturnTo();
  const verificationProvider: 'Firebase' | 'Server' = registration
    ? registration.phoneProvider === 'Firebase'
      ? 'Firebase'
      : 'Server'
    : provider;
  const update = (key: keyof typeof form, value: string | boolean) => setForm((current) => ({ ...current, [key]: value }));

  function validateDetails() {
    const next: Record<string, string> = {};
    if (form.fullName.trim().length < 2) next.fullName = 'Vui lòng nhập họ tên đầy đủ.';
    if (!/^\S+@\S+\.\S+$/.test(form.email)) next.email = 'Email chưa đúng định dạng.';
    if (!/^(\+84|84|0)\d{9,10}$/.test(form.phone.replace(/[\s.-]/g, ''))) next.phone = 'Số điện thoại Việt Nam chưa hợp lệ.';
    if (strength.score < 5) next.password = 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.';
    if (form.password !== form.confirmPassword) next.confirmPassword = 'Mật khẩu xác nhận không khớp.';
    if (!form.acceptedTerms) next.terms = 'Bạn cần đồng ý điều khoản sử dụng.';
    setErrors(next); return Object.keys(next).length === 0;
  }

  async function start(event: FormEvent) {
    event.preventDefault();
    if (!validateDetails()) return;

    if (provider === 'Server' && !config.phoneOtpEnabled) {
      notify(
        'OTP điện thoại chưa sẵn sàng',
        'Hãy kiểm tra cấu hình PhoneOtp trong AuthService.',
        'warning'
      );
      return;
    }

    setWorking(true);

    try {
      if (provider === 'Firebase') {
        resetFirebasePhoneOtp();
        setFirebasePhoneOtpReady(false);
      }

      const startPromise = api.startRegistration({
        fullName: form.fullName,
        email: form.email,
        phoneNumber: form.phone,
        password: form.password,
        acceptedTerms: form.acceptedTerms,
        phoneProvider: provider
      });

      const phonePromise =
        provider === 'Firebase'
          ? requestFirebasePhoneOtp(config, form.phone, 'register-recaptcha')
          : Promise.resolve();

      const [startResult, phoneResult] = await Promise.allSettled([
        startPromise,
        phonePromise
      ]);

      if (startResult.status === 'rejected') {
        throw startResult.reason;
      }

      const result = startResult.value;
      setRegistration(result);
      setDemoEmailCode(result.demoEmailCode ?? '');
      setDemoPhoneCode(result.demoPhoneCode ?? '');
      setSecondsLeft(result.expiresInSeconds);
      setCooldown(result.resendCooldownSeconds);
      setStep(2);

      if (provider === 'Firebase') {
        if (phoneResult.status === 'rejected') {
          setFirebasePhoneOtpReady(false);
          notify(
            'Email OTP đã được gửi',
            'SMS chưa gửi được. Hãy bấm “Gửi lại SMS” trước khi xác thực.',
            'warning'
          );
        } else {
          setFirebasePhoneOtpReady(true);
          notify(
            'Đã gửi hai mã xác thực',
            'Kiểm tra email và tin nhắn SMS của bạn.',
            'success'
          );
        }
      } else {
        notify(
          'Đã gửi hai mã xác thực',
          'Kiểm tra email và tin nhắn SMS của bạn.',
          'success'
        );
      }
    } catch (error) {
      notify('Không thể bắt đầu đăng ký', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }

  async function verify(event: FormEvent) {
    event.preventDefault();

    if (!registration) {
      notify(
        'Không tìm thấy yêu cầu đăng ký',
        'Hãy quay lại và gửi OTP lần nữa.',
        'error'
      );
      return;
    }

    if (!/^\d{6}$/.test(emailCode)) {
      notify(
        'Mã email chưa hợp lệ',
        'OTP email phải gồm đúng 6 chữ số.',
        'warning'
      );
      return;
    }

    if (!/^\d{6}$/.test(phoneCode)) {
      notify(
        'Mã điện thoại chưa hợp lệ',
        'OTP số điện thoại phải gồm đúng 6 chữ số.',
        'warning'
      );
      return;
    }

    if (secondsLeft <= 0) {
      notify('Mã OTP đã hết hạn', 'Hãy gửi lại mã xác thực.', 'warning');
      return;
    }

    if (verificationProvider === 'Firebase' && !firebasePhoneOtpReady) {
      notify(
        'SMS OTP chưa sẵn sàng',
        'Hãy bấm “Gửi lại SMS” rồi nhập mã mới.',
        'warning'
      );
      return;
    }

    setWorking(true);

    try {
      const firebasePhoneIdToken =
        verificationProvider === 'Firebase'
          ? await confirmFirebasePhoneOtpToken(phoneCode.trim())
          : undefined;

      const session = await api.verifyRegistration({
        registrationId: registration.registrationId,
        emailCode: emailCode.trim(),
        phoneCode:
          verificationProvider === 'Server' ? phoneCode.trim() : undefined,
        firebasePhoneIdToken
      });

      setCompletedSession(session);
      setStep(3);
      notify(
        'Tạo tài khoản thành công',
        'Email và số điện thoại đã được xác thực.',
        'success'
      );
    } catch (error) {
      notify('Xác thực chưa thành công', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }

  async function resend(channel: 'email' | 'phone') {
    if (!registration || cooldown > 0) return;

    setWorking(true);

    try {
      if (channel === 'phone' && verificationProvider === 'Firebase') {
        resetFirebasePhoneOtp();
        setFirebasePhoneOtpReady(false);
        await requestFirebasePhoneOtp(config, form.phone, 'register-recaptcha');
        setFirebasePhoneOtpReady(true);
      } else {
        const result = await api.resendRegistrationOtp(registration.registrationId, channel);
        if (channel === 'email') setDemoEmailCode(result.demoCode ?? '');
        if (channel === 'phone') setDemoPhoneCode(result.demoCode ?? '');
      }

      setCooldown(registration.resendCooldownSeconds);
      setSecondsLeft(registration.expiresInSeconds);
      notify(
        'Đã gửi lại mã',
        channel === 'email'
          ? 'Kiểm tra hộp thư email.'
          : 'Kiểm tra tin nhắn SMS.',
        'success'
      );
    } catch (error) {
      if (channel === 'phone' && verificationProvider === 'Firebase') {
        setFirebasePhoneOtpReady(false);
      }
      notify('Không gửi lại được mã', friendlyError(error), 'error');
    } finally {
      setWorking(false);
    }
  }


  return <AuthShell navigate={navigate} title={step === 1 ? 'Tạo tài khoản mới' : step === 2 ? 'Xác thực tài khoản' : 'Đăng ký hoàn tất'} subtitle={step === 1 ? 'Xác thực đồng thời email và số điện thoại để bảo vệ tài khoản đấu giá.' : step === 2 ? 'Nhập hai mã OTP đã được gửi cùng lúc.' : 'Tài khoản đã sẵn sàng để tham gia các phiên đấu giá.'}>
    <AuthRuntimeNotice status={configStatus} error={configError} onRetry={retryConfig} />
    <Stepper current={step} />
    {step === 1 && <form className="modern-form" onSubmit={start}>
      <div className="form-grid two"><Field label="Họ và tên" error={errors.fullName}><input value={form.fullName} onChange={(event) => update('fullName', event.target.value)} placeholder="Nguyễn Văn A" /></Field><Field label="Số điện thoại" error={errors.phone}><input type="tel" inputMode="tel" autoComplete="tel" value={form.phone} onChange={(event) => update('phone', event.target.value)} placeholder="0901 234 567" /></Field></div>
      <Field label="Email" error={errors.email}><input value={form.email} onChange={(event) => update('email', event.target.value)} type="email" placeholder="ban@vidu.vn" /></Field>
      <Field label="Mật khẩu" error={errors.password}><div className="password-input"><input value={form.password} onChange={(event) => update('password', event.target.value)} type={showPassword ? 'text' : 'password'} placeholder="Tạo mật khẩu mạnh" /><button type="button" onClick={() => setShowPassword((value) => !value)}><EyeIcon closed={showPassword} /></button></div></Field>
      <PasswordStrength value={form.password} />
      <Field label="Xác nhận mật khẩu" error={errors.confirmPassword}><input value={form.confirmPassword} onChange={(event) => update('confirmPassword', event.target.value)} type={showPassword ? 'text' : 'password'} /></Field>
      <label className="check-line terms"><input type="checkbox" checked={form.acceptedTerms} onChange={(event) => update('acceptedTerms', event.target.checked)} /><span>Tôi đồng ý với <button type="button" className="inline-link">Điều khoản sử dụng</button> và <button type="button" className="inline-link">Chính sách bảo mật</button>.</span></label>{errors.terms && <small className="field-message error standalone">{errors.terms}</small>}
      {provider === 'Firebase' && <div id="register-recaptcha" className="firebase-recaptcha" />}
      <button className="auth-submit" disabled={working} type="submit">{working ? 'ĐANG GỬI OTP...' : 'TIẾP TỤC XÁC THỰC'}</button>
    </form>}
    {step === 2 && registration && <form className="modern-form" onSubmit={verify}>
      <div className="verification-summary"><div><span>✉</span><p><strong>Email</strong><small>{registration.emailMasked}</small></p></div><b>+</b><div><span>☎</span><p><strong>Số điện thoại</strong><small>{registration.phoneMasked}</small></p></div></div>
      <OtpInput label="OTP gửi qua email" value={emailCode} onChange={setEmailCode} />
      <OtpInput label="OTP gửi qua SMS" value={phoneCode} onChange={setPhoneCode} />
      {config.demoOtpVisible && demoPhoneCode && <DemoOtpBox label="OTP điện thoại dùng cho chế độ demo" code={demoPhoneCode} onUse={() => setPhoneCode(demoPhoneCode)} />}
      {verificationProvider === 'Firebase' && <div id="register-recaptcha" className="firebase-recaptcha" />}
      {verificationProvider === 'Firebase' && !firebasePhoneOtpReady && <div className="auth-runtime-alert warning" role="alert"><span>!</span><div><strong>SMS OTP chưa được khởi tạo</strong><small>Hãy bấm “Gửi lại SMS” trước khi xác thực.</small></div></div>}
      <div className="otp-meta"><span>Mã hết hạn sau <strong>{formatClock(secondsLeft)}</strong></span><span>{verificationProvider === 'Firebase' ? 'Firebase Phone Auth' : config.phoneOtpMode}</span></div>
      <button className="auth-submit" disabled={working || emailCode.length !== 6 || phoneCode.length !== 6 || secondsLeft === 0 || (verificationProvider === 'Firebase' && !firebasePhoneOtpReady)} type="submit">{working ? 'ĐANG XÁC MINH...' : 'XÁC THỰC VÀ TẠO TÀI KHOẢN'}</button>
      <div className="resend-row"><button type="button" disabled={working || cooldown > 0} onClick={() => resend('email')}>Gửi lại email</button><button type="button" disabled={working || cooldown > 0} onClick={() => resend('phone')}>Gửi lại SMS</button><small>{cooldown > 0 ? `Có thể gửi lại sau ${cooldown}s` : 'Có thể gửi lại mã'}</small></div>
      <button type="button" className="back-link" onClick={() => { resetFirebasePhoneOtp(); setFirebasePhoneOtpReady(false); setRegistration(null); setEmailCode(''); setPhoneCode(''); setDemoEmailCode(''); setDemoPhoneCode(''); setStep(1); }}>← Sửa thông tin đăng ký</button>
    </form>}
    {step === 3 && <div className="auth-success"><span>✓</span><h3>Chào mừng bạn đến với BIỂN SỐ VN</h3><p>Email và số điện thoại đã được xác thực. Bạn có thể đăng ký phiên và đặt giá ngay.</p><button type="button" className="auth-submit" onClick={() => { if (completedSession) setAuth(completedSession); navigate(returnTo ?? '/auctions'); }}>KHÁM PHÁ PHIÊN ĐẤU GIÁ</button></div>}
    {step !== 3 && <div className="auth-switch">Đã có tài khoản? <button type="button" onClick={() => navigate(withReturnTo('/login'))}>Đăng nhập</button></div>}
  </AuthShell>;
}

export function ForgotPasswordPage({ navigate, notify }: { navigate: Navigate; notify: Notify }) {
  const [step, setStep] = useState<1 | 2 | 3>(1); const [email, setEmail] = useState(''); const [challengeId, setChallengeId] = useState(''); const [masked, setMasked] = useState(''); const [code, setCode] = useState(''); const [password, setPassword] = useState(''); const [confirm, setConfirm] = useState(''); const [demoCode, setDemoCode] = useState(''); const [working, setWorking] = useState(false);
  async function requestReset(event: FormEvent) { event.preventDefault(); setWorking(true); try { const result = await api.forgotPassword(email); if (!result.challengeId) { notify('Đã tiếp nhận yêu cầu', result.message, 'info'); return; } setChallengeId(result.challengeId); setMasked(result.emailMasked ?? email); setDemoCode(result.demoCode ?? ''); setStep(2); notify('Đã gửi mã đặt lại', 'Vui lòng kiểm tra email.', 'success'); } catch (error) { notify('Không thể gửi yêu cầu', friendlyError(error), 'error'); } finally { setWorking(false); } }
  async function reset(event: FormEvent) { event.preventDefault(); if (password !== confirm) return notify('Mật khẩu chưa khớp', 'Vui lòng nhập lại mật khẩu xác nhận.', 'warning'); if (passwordStrength(password).score < 5) return notify('Mật khẩu chưa đủ mạnh', 'Mật khẩu cần ít nhất 8 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.', 'warning'); setWorking(true); try { await api.resetPassword(challengeId, code, password); setStep(3); notify('Đặt lại mật khẩu thành công', 'Tất cả phiên đăng nhập cũ đã bị thu hồi.', 'success'); } catch (error) { notify('Không thể đặt lại mật khẩu', friendlyError(error), 'error'); } finally { setWorking(false); } }
  return <AuthShell navigate={navigate} title={step === 1 ? 'Quên mật khẩu?' : step === 2 ? 'Tạo mật khẩu mới' : 'Mật khẩu đã được cập nhật'} subtitle={step === 1 ? 'Nhập email tài khoản để nhận mã OTP đặt lại mật khẩu.' : step === 2 ? `Mã đã được gửi đến ${masked}.` : 'Bạn có thể đăng nhập bằng mật khẩu mới.'}>
    {step === 1 && <form className="modern-form" onSubmit={requestReset}><Field label="Email tài khoản"><input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required placeholder="ban@vidu.vn" /></Field><button className="auth-submit" disabled={working} type="submit">{working ? 'ĐANG GỬI...' : 'GỬI MÃ ĐẶT LẠI'}</button></form>}
    {step === 2 && <form className="modern-form" onSubmit={reset}><OtpInput label="Mã OTP email" value={code} onChange={setCode} />{demoCode && <DemoOtpBox label="OTP đặt lại mật khẩu dùng cho chế độ demo" code={demoCode} onUse={() => setCode(demoCode)} />}<Field label="Mật khẩu mới"><input type="password" value={password} onChange={(event) => setPassword(event.target.value)} /></Field><PasswordStrength value={password} /><Field label="Xác nhận mật khẩu"><input type="password" value={confirm} onChange={(event) => setConfirm(event.target.value)} /></Field><button className="auth-submit" disabled={working || code.length !== 6} type="submit">{working ? 'ĐANG CẬP NHẬT...' : 'ĐẶT LẠI MẬT KHẨU'}</button></form>}
    {step === 3 && <div className="auth-success"><span>✓</span><h3>Đã bảo vệ lại tài khoản</h3><p>Tất cả access token cũ đã bị vô hiệu hóa.</p><button type="button" className="auth-submit" onClick={() => navigate('/login')}>ĐĂNG NHẬP</button></div>}
    {step !== 3 && <button type="button" className="back-link" onClick={() => navigate(withReturnTo('/login'))}>← Quay lại đăng nhập</button>}
  </AuthShell>;
}

function getSafeReturnTo(): string | null {
  const value = new URLSearchParams(window.location.search).get('returnTo');
  if (!value || !value.startsWith('/') || value.startsWith('//')) return null;
  if (/^\/(login|register|forgot-password)(?:[/?#]|$)/.test(value)) return null;
  return value;
}

function withReturnTo(path: string): string {
  const returnTo = getSafeReturnTo();
  return returnTo ? `${path}?returnTo=${encodeURIComponent(returnTo)}` : path;
}

function AuthRuntimeNotice({ status, error, onRetry }: { status: AuthConfigStatus; error: string | null; onRetry: () => void }) {
  if (status === 'ready') return null;
  if (status === 'loading') return <div className="auth-runtime-alert info" role="status"><span>i</span><div><strong>Đang kết nối dịch vụ xác thực</strong><small>Bạn vẫn có thể nhập thông tin trong khi hệ thống tải cấu hình.</small></div></div>;
  return <div className="auth-runtime-alert warning" role="alert"><span>!</span><div><strong>Không tải được cấu hình xác thực</strong><small>{error || 'Frontend đang dùng chế độ dự phòng qua AuthService.'}</small></div><button type="button" onClick={onRetry}>Thử lại</button></div>;
}

function AuthShell({ navigate, title, subtitle, children }: { navigate: Navigate; title: string; subtitle: string; children: React.ReactNode }) {
  return (
    <div className="auth-page modern-auth">
      <section className="auth-visual modern">
        <div className="auth-visual-content">
          <Brand navigate={navigate} />
          <div className="auth-proof">
            <span>TRẢI NGHIỆM ĐẤU GIÁ TRỰC TUYẾN</span>
            <h2>Một tài khoản.<br />Toàn bộ hành trình đấu giá.</h2>
            <p>Đăng ký phiên, theo dõi mức giá và quản lý giao dịch trong một không gian an toàn, rõ ràng.</p>
          </div>
          <div className="auth-benefit-list">
            <div><p><strong>Xác thực hai lớp</strong></p></div>
            <div><p><strong>Cập nhật thời gian thực</strong></p></div>
            <div><p><strong>Lịch sử minh bạch</strong></p></div>
          </div>
     
        </div>
      </section>
      <section className="auth-form-wrap modern">
        <div className="auth-form-shell">
          <button type="button" className="auth-home-link" onClick={() => navigate('/')}>← Về trang chủ</button>
          <div className="auth-card modern-card">
            <span className="eyebrow">BIỂN SỐ VN</span>
            <h1>{title}</h1>
            <p className="auth-subtitle">{subtitle}</p>
            {children}
          </div>
          <p className="auth-help">Cần hỗ trợ? <strong>hotro@biensovn.vn</strong></p>
        </div>
      </section>
    </div>
  );
}
function DemoOtpBox({ label, code, onUse }: { label: string; code: string; onUse: () => void }) { return <div className="demo-otp-box"><div><span>CHẾ ĐỘ DEMO</span><strong>{label}</strong></div><button type="button" onClick={onUse}><code>{code}</code><small>Dùng mã</small></button></div>; }
function OtpInput({ label, value, onChange }: { label: string; value: string; onChange: (value: string) => void }) {
  const inputsRef = useRef<(HTMLInputElement | null)[]>([]);
  const digits = useMemo(() => {
    const chars = value.split('');
    return Array.from({ length: 6 }, (_, index) => chars[index] ?? '');
  }, [value]);

  const handleChange = (index: number, char: string) => {
    const clean = char.replace(/\D/g, '');
    if (!clean) {
      const next = digits.slice();
      next[index] = '';
      onChange(next.join(''));
      return;
    }
    if (clean.length > 1) {
      // Pasted multiple digits
      const next = digits.slice();
      let lastIdx = index;
      for (let i = 0; i < clean.length && index + i < 6; i++) {
        next[index + i] = clean[i];
        lastIdx = index + i;
      }
      onChange(next.join(''));
      const focusTarget = Math.min(5, lastIdx + 1);
      inputsRef.current[focusTarget]?.focus();
      return;
    }
    const next = digits.slice();
    next[index] = clean;
    onChange(next.join(''));
    if (index < 5) {
      inputsRef.current[index + 1]?.focus();
    }
  };

  const handleKeyDown = (index: number, event: React.KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Backspace') {
      if (!digits[index] && index > 0) {
        event.preventDefault();
        const next = digits.slice();
        next[index - 1] = '';
        onChange(next.join(''));
        inputsRef.current[index - 1]?.focus();
      }
    } else if (event.key === 'ArrowLeft' && index > 0) {
      event.preventDefault();
      inputsRef.current[index - 1]?.focus();
    } else if (event.key === 'ArrowRight' && index < 5) {
      event.preventDefault();
      inputsRef.current[index + 1]?.focus();
    }
  };

  const handlePaste = (event: React.ClipboardEvent) => {
    event.preventDefault();
    const pasted = event.clipboardData.getData('text').replace(/\D/g, '').slice(0, 6);
    if (!pasted) return;
    onChange(pasted);
    const targetIdx = Math.min(5, pasted.length);
    inputsRef.current[targetIdx]?.focus();
  };

  return (
    <div className="segmented-otp-wrap">
      <div className="segmented-otp-header">
        <label className="segmented-otp-label">{label}</label>
        <span className="segmented-otp-badge">{value.length}/6 số</span>
      </div>
      <div className="segmented-otp-boxes" onPaste={handlePaste}>
        {Array.from({ length: 6 }).map((_, index) => (
          <input
            key={index}
            ref={(element) => { inputsRef.current[index] = element; }}
            type="text"
            inputMode="numeric"
            autoComplete="one-time-code"
            pattern="[0-9]*"
            maxLength={1}
            value={digits[index]}
            onChange={(event) => handleChange(index, event.target.value)}
            onKeyDown={(event) => handleKeyDown(index, event)}
            className={`otp-digit-box ${digits[index] ? 'filled' : ''}`}
            aria-label={`Số ${index + 1}`}
          />
        ))}
      </div>
    </div>
  );
}
function Stepper({ current }: { current: number }) { return <div className="auth-stepper">{[['1', 'Thông tin'], ['2', 'Xác thực'], ['3', 'Hoàn tất']].map(([number, label], index) => <div className={current > index + 1 ? 'done' : current === index + 1 ? 'active' : ''} key={number}><span>{current > index + 1 ? '✓' : number}</span><small>{label}</small></div>)}</div>; }
function PasswordStrength({ value }: { value: string }) { const result = passwordStrength(value); return <div className="password-strength"><div className={`strength-bars score-${result.score}`}>{[1, 2, 3, 4, 5].map((item) => <i key={item} className={item <= result.score ? 'active' : ''} />)}</div><div className="password-rules">{result.rules.map((rule) => <span className={rule.ok ? 'ok' : ''} key={rule.label}>{rule.ok ? '✓' : '○'} {rule.label}</span>)}</div></div>; }
function passwordStrength(password: string) { const rules = [{ label: 'Tối thiểu 8 ký tự', ok: password.length >= 8 }, { label: 'Có chữ hoa', ok: /[A-Z]/.test(password) }, { label: 'Có chữ thường', ok: /[a-z]/.test(password) }, { label: 'Có chữ số', ok: /\d/.test(password) }, { label: 'Có ký tự đặc biệt', ok: /[^A-Za-z0-9]/.test(password) }]; return { score: rules.filter((item) => item.ok).length, rules }; }
function formatClock(seconds: number) { return `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`; }
