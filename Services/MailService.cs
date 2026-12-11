using System.Net;
using System.Net.Mail;
using System.Text;
using CameraMonitor.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Services;

public class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string? From { get; set; }
    public string FromName { get; set; } = "Camera Monitor";
}

public class MailService(IOptions<SmtpOptions> options, AppDbContext db, SecretProtector protector)
{
    /// <summary>Cấu hình đang dùng: ưu tiên cấu hình nhập trên web (CSDL), nếu chưa có thì lấy từ appsettings.json.</summary>
    public async Task<(SmtpOptions Options, string Source)> GetEffectiveAsync(CancellationToken ct = default)
    {
        var row = await db.MailSettings.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is not null && !string.IsNullOrWhiteSpace(row.Host))
        {
            string? password = null;
            try { password = protector.Unprotect(row.PasswordProtected); } catch { /* mất khoá mã hoá: coi như chưa có mật khẩu */ }
            return (new SmtpOptions
            {
                Host = row.Host, Port = row.Port, EnableSsl = row.EnableSsl,
                User = row.Username, Password = password,
                From = row.FromAddress, FromName = row.FromName
            }, "db");
        }
        return (options.Value, "file");
    }

    public async Task<(bool Ok, string? Error)> SendAsync(
        IEnumerable<string> to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var (o, _) = await GetEffectiveAsync(ct);
        return await SendAsync(o, to, subject, htmlBody, ct);
    }

    public async Task<(bool Ok, string? Error)> SendAsync(
        SmtpOptions o, IEnumerable<string> to, string subject, string htmlBody, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(o.Host))
            return (false, "Chưa cấu hình máy chủ email (vào Quản trị → Máy chủ email)");

        var from = string.IsNullOrWhiteSpace(o.From) ? o.User : o.From;
        if (string.IsNullOrWhiteSpace(from))
            return (false, "Chưa cấu hình email người gửi");

        try
        {
            using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl, Timeout = 20_000 };
            if (!string.IsNullOrEmpty(o.User))
                client.Credentials = new NetworkCredential(o.User, o.Password);

            using var msg = new MailMessage
            {
                From = new MailAddress(from, o.FromName, Encoding.UTF8),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true,
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8
            };
            foreach (var addr in to) msg.To.Add(addr);

            await client.SendMailAsync(msg, ct);
            return (true, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var text = ex.InnerException is null ? ex.Message : $"{ex.Message} ({ex.InnerException.Message})";
            if (text.Length > 700) text = text[..700];
            var hint = Explain(text, o);
            return (false, hint is null ? text : $"{hint}  —  Chi tiết từ máy chủ: {text}");
        }
    }

    /// <summary>Dịch lỗi SMTP thường gặp sang gợi ý tiếng Việt.</summary>
    private static string? Explain(string err, SmtpOptions o)
    {
        var e = err.ToLowerInvariant();
        var gmail = (o.Host ?? "").Contains("gmail", StringComparison.OrdinalIgnoreCase);
        if (e.Contains("5.7.8") || e.Contains("username and password not accepted") || e.Contains("application-specific password"))
            return gmail
                ? "Gmail không chấp nhận mật khẩu. Phải dùng MẬT KHẨU ỨNG DỤNG 16 ký tự (bật xác minh 2 bước rồi tạo tại myaccount.google.com/apppasswords), không dùng mật khẩu đăng nhập Gmail."
                : "Máy chủ từ chối tài khoản/mật khẩu. Kiểm tra lại, hoặc dùng mật khẩu ứng dụng nếu tài khoản bật xác minh 2 bước.";
        if (e.Contains("5.7.0") || e.Contains("authentication required") || e.Contains("must issue a starttls"))
            return "Máy chủ yêu cầu đăng nhập qua kết nối mã hoá: hãy tích ô \"Mã hoá STARTTLS/SSL\" và dùng cổng 587 (không dùng 465 hay 25).";
        if (e.Contains("smtpclientauthentication") || e.Contains("5.7.139") || e.Contains("5.7.57"))
            return "Office 365 đang tắt gửi thư bằng SMTP cho tài khoản này. Nhờ quản trị viên bật \"Authenticated SMTP\" cho hộp thư.";
        if (e.Contains("timed out") || e.Contains("timeout"))
            return "Quá thời gian chờ: máy chủ này không truy cập được qua cổng đã nhập (tường lửa/mạng công ty chặn cổng 587?). Kiểm tra máy chủ có ra được Internet không.";
        if (e.Contains("name or service not known") || e.Contains("no such host") || e.Contains("no data of the requested type"))
            return "Không tìm thấy tên máy chủ SMTP. Kiểm tra lại ô \"Máy chủ\" và kết nối Internet/DNS của máy chạy chương trình.";
        if (e.Contains("actively refused") || e.Contains("connection refused"))
            return "Máy chủ từ chối kết nối ở cổng này. Kiểm tra lại cổng (thường là 587).";
        if (e.Contains("ssl") || e.Contains("tls") || e.Contains("handshake"))
            return "Lỗi bắt tay mã hoá. Cổng 465 (SSL ngầm) chưa được hỗ trợ; hãy dùng cổng 587 với STARTTLS.";
        return null;
    }
}
