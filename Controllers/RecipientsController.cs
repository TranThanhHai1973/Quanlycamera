using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/recipients")]
public class RecipientsController(AppDbContext db, MailService mail) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.SmtpReady = !string.IsNullOrWhiteSpace((await mail.GetEffectiveAsync(ct)).Options.Host);
        ViewBag.Logs = await db.NotificationLogs.AsNoTracking()
            .OrderByDescending(n => n.SentAt).Take(15).ToListAsync();
        return View(await db.AlertRecipients.AsNoTracking().OrderBy(r => r.Email).ToListAsync());
    }

    [HttpPost("add")]
    public async Task<IActionResult> Add(RecipientFormVm vm)
    {
        var email = vm.Email?.Trim().ToLowerInvariant() ?? "";
        if (!ModelState.IsValid)
        {
            TempData["Error"] = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage ?? "Email không hợp lệ";
            return RedirectToAction(nameof(Index));
        }
        if (await db.AlertRecipients.AnyAsync(r => r.Email == email))
        {
            TempData["Error"] = "Email này đã có trong danh sách.";
            return RedirectToAction(nameof(Index));
        }
        db.AlertRecipients.Add(new AlertRecipient { Email = email, Name = vm.Name?.Trim(), IsActive = true });
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm {email}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("toggle/{id:int}")]
    public async Task<IActionResult> Toggle(int id)
    {
        var r = await db.AlertRecipients.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        r.IsActive = !r.IsActive;
        await db.SaveChangesAsync();
        TempData["Success"] = r.IsActive ? $"Đã bật nhận thư: {r.Email}" : $"Đã tạm dừng nhận thư: {r.Email}";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await db.AlertRecipients.FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        db.AlertRecipients.Remove(r);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã xoá {r.Email}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("test")]
    public async Task<IActionResult> TestMail(CancellationToken ct)
    {
        var emails = await db.AlertRecipients.Where(r => r.IsActive).Select(r => r.Email).ToListAsync(ct);
        if (emails.Count == 0)
        {
            TempData["Error"] = "Chưa có email nhận nào đang bật.";
            return RedirectToAction(nameof(Index));
        }

        const string subject = "[Camera Monitor] Thư kiểm tra";
        var (ok, error) = await mail.SendAsync(emails, subject,
            "<p>Đây là thư kiểm tra từ hệ thống giám sát camera. Nếu bạn nhận được thư này, cấu hình email đã hoạt động.</p>", ct);

        db.NotificationLogs.Add(new NotificationLog
        {
            Kind = "Thư kiểm tra", Subject = subject,
            Recipients = string.Join(", ", emails), Success = ok, Error = error
        });
        await db.SaveChangesAsync(ct);

        TempData[ok ? "Success" : "Error"] = ok
            ? $"Đã gửi thư kiểm tra tới {emails.Count} địa chỉ."
            : "Gửi thư thất bại: " + error;
        return RedirectToAction(nameof(Index));
    }
}
