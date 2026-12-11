using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/sync-settings")]
public class SyncSettingsController(AppDbContext db, IOptions<MonitoringOptions> options) : Controller
{
    private async Task Fill(SyncSettingsVm vm, CancellationToken ct)
    {
        vm.LastCheck = await db.Nvrs.MaxAsync(n => n.LastCheckedAt, ct);
        vm.NvrCount = await db.Nvrs.CountAsync(n => n.MonitoringEnabled, ct);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var row = await db.MonitorSettings.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        var vm = row is null
            ? new SyncSettingsVm { IntervalMinutes = Math.Clamp(options.Value.IntervalMinutes, 1, 60), ConfirmFailures = Math.Clamp(options.Value.ConfirmFailures, 1, 10) }
            : new SyncSettingsVm { IntervalMinutes = row.IntervalMinutes, ConfirmFailures = row.ConfirmFailures, Saved = true, UpdatedAt = row.UpdatedAt };
        await Fill(vm, ct);
        return View(vm);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(SyncSettingsVm vm, CancellationToken ct)
    {
        if (!ModelState.IsValid) { await Fill(vm, ct); return View(nameof(Index), vm); }

        var row = await db.MonitorSettings.FirstOrDefaultAsync(m => m.Id == 1, ct);
        if (row is null) { row = new MonitorSetting { Id = 1 }; db.MonitorSettings.Add(row); }
        row.IntervalMinutes = vm.IntervalMinutes;
        row.ConfirmFailures = vm.ConfirmFailures;
        row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync(ct);

        TempData["Success"] = "Đã lưu chu kỳ đồng bộ. Hệ thống áp dụng trong vòng 10 giây, không cần khởi động lại.";
        return RedirectToAction(nameof(Index));
    }
}
