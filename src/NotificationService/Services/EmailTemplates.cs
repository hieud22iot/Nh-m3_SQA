using System.Net;

namespace NotificationService.Services;

public static class EmailTemplates
{
    public static (string Subject, string Html, string Text) Welcome(string fullName, string email, string authMethod, DateTimeOffset createdAt)
    {
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeEmail = WebUtility.HtmlEncode(email);
        var subject = "[BIỂN SỐ VN] Tạo tài khoản thành công";
        var html = Layout("Chào mừng bạn đến với BIỂN SỐ VN", $"""
            <p>Xin chào <strong>{safeName}</strong>,</p>
            <p>Tài khoản BIỂN SỐ VN của bạn đã được tạo thành công.</p>
            <table class="info">
              <tr><td>Email</td><td>{safeEmail}</td></tr>
              <tr><td>Phương thức</td><td>{WebUtility.HtmlEncode(authMethod)}</td></tr>
              <tr><td>Thời gian</td><td>{createdAt:dd/MM/yyyy HH:mm} UTC</td></tr>
            </table>
            <p>Bạn có thể đăng nhập để đăng ký, đặt cọc mô phỏng và tham gia các phiên đấu giá.</p>
            """);
        var text = $"Xin chào {fullName},\n\nTài khoản BIỂN SỐ VN đã được tạo thành công.\nEmail: {email}\nPhương thức: {authMethod}\nThời gian: {createdAt:dd/MM/yyyy HH:mm} UTC\n\nTrân trọng, BIỂN SỐ VN";
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) RegistrationOtp(string fullName, string email, string code, DateTimeOffset expiresAt)
    {
        var subject = "[BIỂN SỐ VN] Mã xác thực đăng ký";
        var html = Layout("Xác thực tài khoản BIỂN SỐ VN", $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Mã OTP xác thực email của bạn là:</p>
            <div class="otp">{WebUtility.HtmlEncode(code)}</div>
            <p>Mã có hiệu lực đến <strong>{expiresAt:HH:mm dd/MM/yyyy} UTC</strong>. Không chia sẻ mã này cho bất kỳ ai.</p>
            """);
        var text = $"Xin chào {fullName},\n\nMã OTP xác thực email BIỂN SỐ VN: {code}\nHết hạn: {expiresAt:HH:mm dd/MM/yyyy} UTC\n\nKhông chia sẻ mã này cho bất kỳ ai.";
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) PasswordResetOtp(string fullName, string email, string code, DateTimeOffset expiresAt)
    {
        var subject = "[BIỂN SỐ VN] Mã đặt lại mật khẩu";
        var html = Layout("Đặt lại mật khẩu", $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Mã đặt lại mật khẩu của bạn là:</p>
            <div class="otp">{WebUtility.HtmlEncode(code)}</div>
            <p>Mã có hiệu lực đến <strong>{expiresAt:HH:mm dd/MM/yyyy} UTC</strong>. Bỏ qua email này nếu bạn không yêu cầu đặt lại mật khẩu.</p>
            """);
        var text = $"Xin chào {fullName},\n\nMã đặt lại mật khẩu BIỂN SỐ VN: {code}\nHết hạn: {expiresAt:HH:mm dd/MM/yyyy} UTC.";
        return (subject, html, text);
    }

    public static (string Subject, string Html, string Text) Winner(string fullName, string email, string plateNumber, decimal winningAmount, decimal depositAmount, DateTimeOffset closedAt, int extensionCount)
    {
        var due = Math.Max(0, winningAmount - depositAmount);
        var subject = $"[BIỂN SỐ VN] Chúc mừng bạn trúng đấu giá biển số {plateNumber}";
        var html = Layout("Chúc mừng bạn đã trúng đấu giá", $"""
            <p>Xin chào <strong>{WebUtility.HtmlEncode(fullName)}</strong>,</p>
            <p>Bạn là người trúng phiên đấu giá biển số:</p>
            <div class="plate">{WebUtility.HtmlEncode(plateNumber)}</div>
            <table class="info">
              <tr><td>Giá trúng</td><td>{winningAmount:N0} VNĐ</td></tr>
              <tr><td>Tiền đặt trước</td><td>{depositAmount:N0} VNĐ</td></tr>
              <tr><td>Còn phải thanh toán</td><td>{due:N0} VNĐ</td></tr>
              <tr><td>Kết thúc</td><td>{closedAt:dd/MM/yyyy HH:mm} UTC</td></tr>
              <tr><td>Số lần gia hạn</td><td>{extensionCount}</td></tr>
            </table>
            <p>Vui lòng đăng nhập vào hệ thống để xem kết quả và xác nhận thanh toán mô phỏng.</p>
            """);
        var text = $"Xin chào {fullName},\n\nChúc mừng bạn đã trúng đấu giá biển số {plateNumber}.\nGiá trúng: {winningAmount:N0} VNĐ\nTiền đặt trước: {depositAmount:N0} VNĐ\nCòn phải thanh toán: {due:N0} VNĐ\nSố lần gia hạn: {extensionCount}\n\nTrân trọng, BIỂN SỐ VN";
        return (subject, html, text);
    }

    private static string Layout(string heading, string content) => $$"""
        <!doctype html><html lang="vi"><head><meta charset="utf-8"><style>
        body{margin:0;background:#f3f6fb;font-family:Arial,'Segoe UI',sans-serif;color:#14233d}
        .wrap{max-width:640px;margin:25px auto;background:#fff;border:1px solid #dce5f2;border-radius:14px;overflow:hidden}
        .head{padding:25px 30px;background:#1558dc;color:#fff} .head h1{font-size:22px;margin:0}
        .body{padding:28px 30px;line-height:1.65} .info{width:100%;border-collapse:collapse;margin:20px 0}
        .info td{padding:10px;border-bottom:1px solid #e8edf5} .info td:first-child{color:#657792;width:42%}
        .otp{margin:20px auto;padding:14px;text-align:center;background:#eef4ff;border:1px solid #bfd2ff;border-radius:10px;font-size:32px;font-weight:900;letter-spacing:8px;color:#1558dc}.plate{margin:20px auto;padding:13px;text-align:center;border:4px solid #172238;border-radius:9px;font-size:29px;font-weight:900;letter-spacing:2px}
        .foot{padding:18px 30px;background:#f5f8fd;color:#71819a;font-size:12px}
        </style></head><body><div class="wrap"><div class="head"><h1>{{WebUtility.HtmlEncode(heading)}}</h1></div><div class="body">{{content}}</div><div class="foot">Đây là email tự động từ hệ thống BIỂN SỐ VN.</div></div></body></html>
        """;
}
