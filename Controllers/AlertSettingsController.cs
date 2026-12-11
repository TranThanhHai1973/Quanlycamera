using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/alert-settings")]
public class AlertSettingsController(AppDbContext db, IOptions<MonitoringOptions> options) : Controller
{
    private const int MaxSlots = 12;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var row = await db.AlertSettings.AsNoTracking().FirstOrDefaultAsync(a => a.Id == 1, ct);
        if (row is not null)
        {
            var slots = AlertPolicy.ParseSlots(row.SendTimes);
            return View(new AlertSettingsVm
            {
                MaxMails = row.MaxMailsPerIncident, IntervalDays = row.ResendIntervalDays,
                UseSlots = slots.Length > 0,
                Times = slots.Select(t => t.ToString(@"hh\:mm")).ToList(),
                NotifyImmediately = row.NotifyImmediately,
                Saved = true, UpdatedAt = row.UpdatedAt
            });
        }

        var o = options.Value;
        return View(new AlertSettingsVm { MaxMails = o.RemindDaily ? 0 : 1, IntervalDays = 1 });
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(AlertSettingsVm vm, CancellationToken ct)
    {
        // Chuẩn hoá danh sách giờ: bỏ ô trống/trùng/sai, sắp xếp tăng dần.
        var parsed = AlertPolicy.ParseSlots(string.Join(",", vm.Times ?? []));
        vm.Times = parsed.Select(t => t.ToString(@"hh\:mm")).ToList();

        if (vm.UseSlots)
        {
            if (vm.Times.Count == 0)
                ModelState.AddModelError("", "Hãy thêm ít nhất một khung giờ (hoặc tắt chế độ gửi theo khung giờ).");
            else if (vm.Times.Count > MaxSlots)
                ModelState.AddModelError("", $"Tối đa {MaxSlots} khung giờ mỗi ngày.");
        }
        if (!ModelState.IsValid) return View(nameof(Index), vm);

        var row = await db.AlertSettings.FirstOrDefaultAsync(a => a.Id == 1, ct);
        if (row is null)
        {
            row = new AlertSetting { Id = 1 };
            db.AlertSettings.Add(row);
        }
        row.MaxMailsPerIncident = vm.MaxMails;
        row.ResendIntervalDays = vm.IntervalDays;
        row.SendTimes = vm.UseSlots ? string.Join(",", vm.Times) : null;
        row.NotifyImmediately = vm.NotifyImmediately;
        row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);

        TempData["Success"] = "Đã lưu quy tắc gửi thư. Áp dụng từ vòng kiểm tra kế tiếp.";
        return RedirectToAction(nameof(Index));
    }
}
