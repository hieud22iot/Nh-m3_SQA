# BIỂN SỐ VN — Frontend đã sửa font tiếng Việt

Frontend sử dụng React 18, TypeScript và Vite.

## Nội dung đã sửa

- Loại bỏ `Impact` khỏi logo, tiêu đề hero, màn hình đăng nhập và footer.
- Chuyển sang font hệ thống hỗ trợ đầy đủ dấu tiếng Việt: `Arial Black`, `Segoe UI`, `Arial`.
- Điều chỉnh kích thước, line-height và letter-spacing để dấu không bị tách hoặc chồng lên chữ.
- Không tải font từ Google Fonts nên hoạt động cả khi máy không có Internet.
- Giữ nguyên toàn bộ chức năng, API, SignalR và giao diện responsive.
- Docker build đã cài đầy đủ TypeScript/Vite dependency.

## Thay thế vào project

1. Dừng frontend hiện tại:

```powershell
docker compose stop frontend
```

2. Đổi tên hoặc xóa thư mục `frontend` cũ trong project.
3. Chép thư mục `frontend` trong gói này vào đúng thư mục gốc của project.
4. Build lại không dùng cache:

```powershell
docker compose build --no-cache frontend
docker compose up -d --force-recreate frontend
```

5. Mở `http://localhost:3000` và nhấn `Ctrl + Shift + R`.

## Chạy trực tiếp để phát triển

```bash
npm ci --include=dev
npm run dev
```

## Kiểm tra build production

```bash
npm run build
```

Bản này đã vượt qua `npm run build` thành công.
