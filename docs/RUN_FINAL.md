# Hướng dẫn chạy bản Final

## 1. Yêu cầu

- Docker Desktop có Docker Compose v2.
- Tối thiểu 8 GB RAM; nên dành 5–6 GB cho Docker.
- Các cổng trống: `3000`, `8081`, `11433`, `6379`, `5672`, `15672`.

## 2. Chuẩn bị `.env`

```powershell
Copy-Item .env.example .env
```

Hoặc:

```bash
cp .env.example .env
```

Không dùng nguyên secret demo khi đưa hệ thống lên server công khai.

## 3. Chạy sạch lần đầu hoặc sau khi nâng cấp schema

Project dùng `EnsureCreated`. Vì vậy khi thêm entity/cột mới, database volume cũ sẽ không tự migrate.

```bash
docker compose down -v --remove-orphans
docker compose up -d --build
```

Theo dõi trạng thái:

```bash
docker compose ps
docker compose logs -f gateway frontend auth-service notification-service
```

## 4. Kiểm tra nhanh

```bash
curl http://localhost:8081/health
curl http://localhost:8081/api/auth/config
curl http://localhost:8081/api/health/auth
curl http://localhost:8081/api/health/auction
curl http://localhost:8081/api/health/bidding
```

Trên Windows PowerShell dùng `curl.exe` nếu alias `curl` gây lỗi.

## 5. Demo đề xuất

1. Đăng nhập admin.
2. Mở Admin Console, xem dashboard và system health.
3. Tạo một phiên đấu giá.
4. Đăng xuất, tạo user mới bằng xác thực kép.
5. Dùng hai trình duyệt hoặc cửa sổ ẩn danh để demo realtime bid.
6. Bid trong 30 giây cuối để demo auto extension.
7. Quay lại admin để xem user, payment, email queue và audit log.

## 6. Chế độ OTP/email

### Demo không cần dịch vụ bên ngoài

```env
FIREBASE_ENABLED=false
PHONE_OTP_MODE=Mock
PHONE_OTP_EXPOSE_DEMO_CODE=true
REGISTRATION_OTP_EXPOSE_DEMO_CODES=true
EMAIL_MODE=Log
```

### Gmail SMTP

```env
EMAIL_MODE=Smtp
EMAIL_HOST=smtp.gmail.com
EMAIL_PORT=587
EMAIL_ENABLE_SSL=true
EMAIL_FROM_ADDRESS=youraccount@gmail.com
EMAIL_USERNAME=youraccount@gmail.com
EMAIL_APP_PASSWORD=YOUR_GOOGLE_APP_PASSWORD
```

### Firebase Phone Auth

- Bật Phone provider trong Firebase Console.
- Thêm `localhost` vào Authorized domains.
- Điền `FIREBASE_*` trong `.env`.
- Tạo khóa service account mới và lưu ngoài Git.

## 7. Frontend local

```bash
cd frontend
cp .env.example .env
npm ci
npm run dev
```

Mở http://localhost:5173.

## 8. Lỗi thường gặp

### Docker báo EOF

```bash
docker compose down --remove-orphans
docker builder prune -f
```

Khởi động lại Docker Desktop rồi chạy lại.

### Warning không đọc được Git commit



### AuthDB thiếu cột/bảng mới

```bash
docker compose down -v --remove-orphans
docker compose up -d --build
```

### Cổng bị chiếm

Kiểm tra:

```powershell
netstat -ano | findstr :3000
netstat -ano | findstr :8081
```

Sau đó dừng process hoặc đổi port mapping trong `docker-compose.yml`.

### Không nhận email

- `EMAIL_MODE=Log`: xem log Notification Service.
- `EMAIL_MODE=Smtp`: kiểm tra Gmail App Password, không dùng mật khẩu Gmail thông thường.

### Firebase lỗi `auth/unauthorized-domain`

Thêm domain đang dùng vào Firebase Authentication → Settings → Authorized domains.

## 9. Dừng hệ thống

Giữ dữ liệu:

```bash
docker compose down
```

Xóa toàn bộ dữ liệu demo:

```bash
docker compose down -v --remove-orphans
```
