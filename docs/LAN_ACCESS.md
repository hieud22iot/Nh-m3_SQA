# Truy cập từ nhiều laptop cùng mạng LAN

`localhost` luôn trỏ về chính máy đang mở trình duyệt. Các laptop khác phải dùng IPv4 của máy chạy Docker.

## Máy chạy Docker

```powershell
ipconfig
```

Tìm `IPv4 Address`, ví dụ `192.168.1.105`.

Kiểm tra port:

```powershell
docker compose ps
```

Frontend phải hiển thị `0.0.0.0:3000->80/tcp`.

Mở firewall bằng PowerShell chạy quyền Administrator:

```powershell
New-NetFirewallRule -DisplayName "BienSoVN Frontend 3000" -Direction Inbound -Protocol TCP -LocalPort 3000 -Action Allow -Profile Private
```

## Máy khách

```powershell
Test-NetConnection 192.168.1.105 -Port 3000
```

Sau đó mở `http://192.168.1.105:3000`.

Nếu không vào được, kiểm tra mạng đang ở chế độ Private, tắt VPN và không dùng Wi-Fi Guest/AP Isolation.
