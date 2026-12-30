# Validation Final

Đã thực hiện trong môi trường tạo gói:

- `npm ci`: thành công.
- `npm run build`: thành công (`tsc -b` và `vite build`).
- Vite production output tạo thành công trong `frontend/dist`.
- Parse `docker-compose.yml` bằng YAML parser: thành công.
- Kiểm tra JSON/XML/cấu trúc file project: thành công.
- Quét secret: không còn Firebase private key, Twilio token hoặc Gmail App Password thật trong gói.
- Kiểm tra route frontend với endpoint backend: các route sử dụng đều có endpoint tương ứng.

Môi trường tạo gói không có Docker daemon/.NET SDK, nên việc chạy đồng thời SQL Server, RabbitMQ, Redis và sáu microservice cần được xác nhận trên máy có Docker Desktop bằng:

```powershell
docker compose down -v --remove-orphans
docker compose up -d --build
docker compose ps
```
