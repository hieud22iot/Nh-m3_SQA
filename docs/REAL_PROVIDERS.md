# Bật Firebase, Twilio và SMTP thật

Mặc định project chạy bằng Mock OTP và Email Log. Chỉ bật dịch vụ thật sau khi đã tạo credential mới.

## Twilio Verify

```env
ASPNETCORE_ENVIRONMENT=Production
FIREBASE_ENABLED=false
FIREBASE_PHONE_ENABLED=false
PHONE_OTP_ENABLED=true
PHONE_OTP_MODE=Twilio
PHONE_OTP_EXPOSE_DEMO_CODE=false
TWILIO_ACCOUNT_SID=...
TWILIO_AUTH_TOKEN=...
TWILIO_VERIFY_SERVICE_SID=...
REGISTRATION_OTP_EXPOSE_DEMO_CODES=false
```

Tài khoản Twilio Trial chỉ gửi được tới số điện thoại đã xác minh và có thể cần bật quyền gửi SMS tới Việt Nam.

## Firebase Google/Phone

```env
FIREBASE_ENABLED=true
FIREBASE_GOOGLE_ENABLED=true
FIREBASE_PHONE_ENABLED=true
PHONE_OTP_ENABLED=true
PHONE_OTP_MODE=Firebase
```

Điền toàn bộ `FIREBASE_WEB_*`, thay nội dung `secrets/firebase-service-account.json` bằng service account mới, bật provider trong Firebase Authentication và thêm domain truy cập vào Authorized domains.

## Gmail SMTP

```env
EMAIL_MODE=Smtp
EMAIL_HOST=smtp.gmail.com
EMAIL_PORT=587
EMAIL_ENABLE_SSL=true
EMAIL_FROM_ADDRESS=your@gmail.com
EMAIL_USERNAME=your@gmail.com
EMAIL_APP_PASSWORD=YOUR_NEW_APP_PASSWORD
```

Dùng App Password, không dùng mật khẩu Gmail thông thường.
