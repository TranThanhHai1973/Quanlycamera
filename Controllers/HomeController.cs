using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize]
public class HomeController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var vm = await BuildAsync();
        ViewBag.FactoryOptions = vm.Factories.Select(f => new SelectListItem(f.Name, f.Id.ToString())).ToList();
        return View(vm);
    }

    /// <summary>Phần lưới trạng thái, được trang tải lại định kỳ.</summary>
    [HttpGet]
    public async Task<IActionResult> Grid() => PartialView("_Grid", await BuildAsync());

    [Authorize(Roles = "Admin"), HttpPost]
    public async Task<IActionResult> CheckNow([FromServices] MonitorEngine engine, CancellationToken ct)
    {
        var ran = await engine.RunOnceAsync(ct);
        TempData[ran ? "Success" : "Error"] = ran
            ? "Đã kiểm tra xong tất cả đầu ghi."
            : "Một vòng kiểm tra khác đang chạy, vui lòng thử lại sau ít giây.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<DashboardVm> BuildAsync()
    {
        var factories = await db.Factories
            .AsNoTracking()
            .Where(f => f.IsActive)
            .Include(f => f.Nvrs).ThenInclude(n => n.Cameras.Where(c => c.IsActive))
            .OrderBy(f => f.Name)
            .ToListAsync();

        var vm = new DashboardVm { Factories = factories };
        DateTime? last = null;

        foreach (var f in factories)
        {
            f.Nvrs = f.Nvrs.OrderBy(n => n.Name).ToList();
            foreach (var n in f.Nvrs)
            {
                if (n.LastCheckedAt is { } t && (last is null || t > last)) last = t;
                foreach (var c in n.Cameras)
                {
                    vm.Total++;
                    switch (c.Status)
                    {
                        case CameraStatus.Up: vm.Up++; break;
                        case CameraStatus.Down:
                            vm.Down++;
                            vm.DownList.Add(new DownRow { Camera = c, Nvr = n, Factory = f });
                            break;
                        case CameraStatus.Suspect: vm.Suspect++; break;
                        default: vm.Unknown++; break;
                    }
                }
            }
        }

        vm.DownList = vm.DownList
            .OrderBy(d => d.Camera.LastStatusChangeAt ?? DateTime.MaxValue)
            .ToList();
        vm.LastCheck = last;
        return vm;
    }
}
