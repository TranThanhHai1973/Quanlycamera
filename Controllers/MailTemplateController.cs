using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/mail-template")]
public class MailTemplateController(AppDbContext db, MailService mail, IOptions<MonitoringOptions> options) : Controller
{
    private IActionResult Show(MailTemplateVm vm, MailTexts t)
    {
        (vm.PreviewSubject, vm.PreviewHtml) = MailComposer.BuildSample(t, options.Value.PublicUrl);
        return View(nameof(Index), vm);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var row = await db.MailTemplates.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        var t = MailTexts.From(row);
        return Show(new MailTemplateVm
        {
            Subject = t.Subject, Heading = t.Heading, Intro = t.Intro, Footer = t.Footer, ButtonText = t.ButtonText,
            Saved = row is not null, UpdatedAt = row?.UpdatedAt
        }, t);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(MailTemplateVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Show(vm, new MailTexts(vm.Subject ?? "", vm.Heading ?? "", vm.Intro ?? "", vm.Footer ?? "", vm.ButtonText ?? ""));

        var row = await db.MailTemplates.FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is null)
        {
            row = new MailTemplate { Id = 1 };
            db.MailTemplates.Add(row);
        }
        row.Subject = vm.Subject.Trim();
        row.Heading = vm.Heading.Trim();
        row.Intro = vm.Intro?.Trim() ?? "";
        row.Footer = vm.Footer?.Trim() ?? "";
        row.ButtonText = vm.ButtonText.Trim();
        row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);

        TempData["Success"] = "Đã lưu nội dung thư. Áp dụng cho các thư cảnh báo từ giờ trở đi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        var row = await db.MailTemplates.FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is not null) { db.MailTemplates.Remove(row); await db.SaveChangesAsync(ct); }
        TempData["Success"] = "Đã khôi phục nội dung thư mặc định.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("send-sample")]
    public async Task<IActionResult> SendSample(string? to, CancellationToken ct)
    {
        to = to?.Trim();
        if (string.IsNullOrEmpty(to) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(to))
        {
            TempData["Error"] = "Nhập một địa chỉ email hợp lệ để nhận thư mẫu.";
            return RedirectToAction(nameof(Index));
        }

        var row = await db.MailTemplates.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        var (subject, html) = MailComposer.BuildSample(MailTexts.From(row), options.Value.PublicUrl);
        subject = "[Thư mẫu] " + subject;
        var (ok, error) = await mail.SendAsync(new[] { to }, subject, html, ct);

        db.NotificationLogs.Add(new NotificationLog { Kind = "Thư mẫu", Subject = subject.Length > 300 ? subject[..300] : subject, Recipients = to, Success = ok, Error = error });
        await db.SaveChangesAsync(ct);

        TempData[ok ? "Success" : "Error"] = ok ? $"Đã gửi thư mẫu tới {to} (dữ liệu camera là giả)." : "Gửi thư thất bại: " + error;
        return RedirectToAction(nameof(Index));
    }
}
