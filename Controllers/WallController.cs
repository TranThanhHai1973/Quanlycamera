using CameraMonitor.Data;
using CameraMonitor.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

/// <summary>Bảng giám sát: toàn bộ camera của mọi nhà máy trên một màn hình, chia khối theo nhà máy.</summary>
[Authorize, Route("wall")]
public class WallController(AppDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var vm = await BuildAsync();
        ViewBag.FactoryOptions = vm.Factories.Select(f => new SelectListItem(f.Name, f.Id.ToString())).ToList();
        return View(vm);
    }

    /// <summary>Phần bảng, được trang tải lại định kỳ.</summary>
    [HttpGet("grid")]
    public async Task<IActionResult> Grid() => PartialView("_WallGrid", await BuildAsync());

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
            foreach (var n in f.Nvrs)
            {
                if (n.LastCheckedAt is { } t && (last is null || t > last)) last = t;
                foreach (var c in n.Cameras)
                {
                    vm.Total++;
                    switch (c.Status)
                    {
                        case CameraStatus.Up: vm.Up++; break;
                        case CameraStatus.Down: vm.Down++; break;
                        case CameraStatus.Suspect: vm.Suspect++; break;
                        default: vm.Unknown++; break;
                    }
                }
            }
        vm.LastCheck = last;
        return vm;
    }
}
