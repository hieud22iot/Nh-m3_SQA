# Test cases tối thiểu

| Mã | Trường hợp | Kết quả mong đợi |
|---|---|---|
| AUTH-01 | Đăng nhập đúng | Trả JWT và thông tin role |
| AUTH-02 | Sai mật khẩu | 401 |
| REG-01 | Bidder đăng ký phiên | Tạo PendingDeposit |
| REG-02 | Đăng ký lặp | Trả bản ghi hiện có, không tạo trùng |
| PAY-01 | Xác nhận deposit | Deposit Paid, phát DepositPaid |
| BID-01 | Chưa deposit | 403 |
| BID-02 | Bid thấp hơn minimum | 409 và trả minimum |
| BID-03 | Bid hợp lệ | 201, cập nhật giá cao nhất |
| BID-04 | Gửi lại cùng idempotency key | Không tạo bid mới |
| BID-05 | Cùng key nhưng amount khác | 409 |
| EXT-01 | Bid khi còn >30 giây | Không gia hạn |
| EXT-02 | Bid khi còn <=30 giây | EndTime = acceptedAt + 30 giây |
| EXT-03 | Nhiều bid cuối phiên | Gia hạn liên tiếp |
| CLOSE-01 | Không có bid trong 30 giây | Scheduler đóng phiên |
| CLOSE-02 | Scheduler và bid chạy đồng thời | Redis lock đảm bảo một trạng thái cuối |
| RESULT-01 | Có winner | Settlement = winning - deposit |
| RESULT-02 | Người không thắng | Tạo refund pending |
| SEC-01 | Bid không JWT | 401 |
| SEC-02 | Bid spam >3 request/giây | 429 |

## AUTH-EXT — Xác thực ngoài

| Mã | Tình huống | Kết quả mong đợi |
|---|---|---|
| AUTH-G01 | Google token hợp lệ, user mới | Tạo Bidder, phát JWT, tạo UserRegistered |
| AUTH-G02 | Google token sai audience | HTTP 401 |
| AUTH-G03 | Google email trùng local account | Liên kết GoogleSubject, không tạo user trùng |
| AUTH-P01 | Yêu cầu OTP Mock | Nhận demoCode 6 số |
| AUTH-P02 | OTP đúng | Tạo/đăng nhập user, phoneVerified=true |
| AUTH-P03 | OTP sai hoặc hết hạn | HTTP 401 |
| AUTH-P04 | Gửi lại trước 45 giây | HTTP 429 |

## EMAIL — Email tự động

| Mã | Tình huống | Kết quả mong đợi |
|---|---|---|
| MAIL-01 | Tạo tài khoản có email | Tạo EmailMessage template Welcome |
| MAIL-02 | User trúng đấu giá | Tạo EmailMessage template AuctionWinner |
| MAIL-03 | Email mode Log | Status Logged, nội dung xuất hiện trong log |
| MAIL-04 | SMTP thành công | Status Sent, SentAt có giá trị |
| MAIL-05 | SMTP lỗi | Retry tối đa 3, sau đó Failed |
| MAIL-06 | RabbitMQ phát event trùng | Không tạo email trùng nhờ ProcessedEvent/unique index |
