# Firebase service account

Không commit khóa riêng Firebase vào Git hoặc gửi kèm file ZIP.

Khi bật Firebase Admin:

1. Tạo khóa mới trong Firebase/Google Cloud Console.
2. Sao chép `firebase-service-account.example.json` thành `firebase-service-account.json`.
3. Điền khóa thật vào file vừa tạo.
4. Mount file đó vào container Auth Service hoặc dùng secret manager.
5. File `firebase-service-account.json` đã được `.gitignore` bỏ qua.

Nếu một khóa đã từng được gửi qua chat, email hoặc commit vào repository, hãy thu hồi khóa đó và tạo khóa mới.
