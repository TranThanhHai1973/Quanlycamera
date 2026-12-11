using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/mail-settings")]
public class MailSettingsController(AppDbContext db, MailService mail, SecretProtector protector) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var row = await db.MailSettings.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is not null)
        {
            return View(new MailSettingsVm
            {
                Host = row.Host, Port = row.Port, EnableSsl = row.EnableSsl, Username = row.Username,
                HasPassword = !string.IsNullOrEmpty(row.PasswordProtected),
                FromAddress = row.FromAddress, FromName = row.FromName,
                Source = "db", UpdatedAt = row.UpdatedAt
            });
        }

        // Chưa lưu trên web: hiển thị giá trị từ appsettings.json (không có mật khẩu) để admin kiểm tra và lưu lại.
        var (o, _) = await mail.GetEffectiveAsync(ct);
        var configured = !string.IsNullOrWhiteSpace(o.Host);
        return View(new MailSettingsVm
        {
            // Chưa cấu hình gì: điền sẵn Gmail (cổng 587, STARTTLS) để admin chỉ cần nhập tài khoản và mật khẩu.
            Host = configured ? o.Host! : "smtp.gmail.com",
            Port = configured ? o.Port : 587,
            EnableSsl = configured ? o.EnableSsl : true,
            Username = o.User,
            HasPassword = false,
            FromAddress = o.From ?? "", FromName = o.FromName,
            Source = configured ? "file" : "none"
        });
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(MailSettingsVm vm, CancellationToken ct)
    {
        var row = await db.MailSettings.FirstOrDefaultAsync(m => m.Id == 1, ct);
        vm.HasPassword = !string.IsNullOrEmpty(row?.PasswordProtected);
        vm.Source = row is null ? "none" : "db";

        // Để trống email người gửi thì dùng chính tài khoản (nếu tài khoản là địa chỉ email).
        if (string.IsNullOrWhiteSpace(vm.FromAddress))
        {
            if (!string.IsNullOrWhiteSpace(vm.Username) && vm.Username.Contains('@'))
                vm.FromAddress = vm.Username.Trim();
            else
                ModelState.AddModelError(nameof(vm.FromAddress), "Nhập email người gửi");
        }
        if (!ModelState.IsValid) return View(nameof(Index), vm);

        if (row is null)
        {
            row = new MailSetting { Id = 1 };
            db.MailSettings.Add(row);
        }
        row.Host = vm.Host.Trim();
        row.Port = vm.Port;
        row.EnableSsl = vm.EnableSsl;
        row.Username = string.IsNullOrWhiteSpace(vm.Username) ? null : vm.Username.Trim();
        row.FromAddress = vm.FromAddress!.Trim();
        row.FromName = string.IsNullOrWhiteSpace(vm.FromName) ? "Camera Monitor" : vm.FromName.Trim();
        row.UpdatedAt = DateTime.Now;

        if (row.Username is null)
            row.PasswordProtected = null;                       // không đăng nhập thì không giữ mật khẩu
        else if (!string.IsNullOrEmpty(vm.Password))
        {
            // Mật khẩu ứng dụng Google hiển thị dạng "abcd efgh ijkl mnop": bỏ khoảng trắng cho chắc.
            var pw = vm.Password.Trim();
            if ((vm.Host ?? "").Contains("gmail", StringComparison.OrdinalIgnoreCase)) pw = pw.Replace(" ", "");
            row.PasswordProtected = protector.Protect(pw);  // để trống = giữ mật khẩu cũ
        }

        await db.SaveChangesAsync(ct);
        TempData["Success"] = "Đã lưu cấu hình máy chủ email. Có hiệu lực ngay, không cần khởi động lại.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test(string? to, CancellationToken ct)
    {
        to = to?.Trim();
        if (string.IsNullOrEmpty(to) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(to))
        {
            TempData["Error"] = "Nhập một địa chỉ email hợp lệ để nhận thư thử.";
            return RedirectToAction(nameof(Index));
        }

        const string subject = "[Camera Monitor] Thư thử cấu hình email";
        var (ok, error) = await mail.SendAsync(new[] { to }, subject,
            "<p>Đây là thư thử từ hệ thống giám sát camera. Nếu bạn nhận được thư này thì máy chủ email đã cấu hình đúng.</p>", ct);

        db.NotificationLogs.Add(new NotificationLog
        {
            Kind = "Thư kiểm tra", Subject = subject, Recipients = to, Success = ok, Error = error
        });
        await db.SaveChangesAsync(ct);

        TempData[ok ? "Success" : "Error"] = ok ? $"Đã gửi thư thử tới {to}." : "Gửi thư thất bại: " + error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        var row = await db.MailSettings.FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is not null)
        {
            db.MailSettings.Remove(row);
            await db.SaveChangesAsync(ct);
        }
        TempData["Success"] = "Đã xoá cấu hình trên web. Hệ thống quay lại dùng mục Smtp trong appsettings.json (nếu có).";
        return RedirectToAction(nameof(Index));
    }
}
