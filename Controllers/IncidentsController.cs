using CameraMonitor.Data;
using CameraMonitor.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize]
public class IncidentsController(AppDbContext db) : Controller
{
    private const int PageSize = 20;

    public async Task<IActionResult> Index(int? factoryId, string? state, string? q, DateTime? from, DateTime? to, int page = 1)
    {
        var query = db.Incidents.AsNoTracking()
            .Include(i => i.Camera).ThenInclude(c => c.Nvr).ThenInclude(n => n.Factory)
            .AsQueryable();

        if (factoryId is not null) query = query.Where(i => i.Camera.Nvr.FactoryId == factoryId);
        if (state == "open") query = query.Where(i => i.ResolvedAt == null);
        else if (state == "closed") query = query.Where(i => i.ResolvedAt != null);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            query = query.Where(i => i.Camera.Name.Contains(t)
                                     || (i.Camera.IpAddress != null && i.Camera.IpAddress.Contains(t))
                                     || i.Camera.Nvr.Name.Contains(t));
        }
        if (from is not null) query = query.Where(i => i.StartedAt >= from.Value.Date);
        if (to is not null) query = query.Where(i => i.StartedAt < to.Value.Date.AddDays(1));

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await query
            .OrderByDescending(i => i.StartedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .ToListAsync();

        var vm = new IncidentsVm
        {
            Items = items, Page = page, TotalPages = totalPages, Total = total,
            FactoryId = factoryId, State = state, Q = q, From = from, To = to,
            Factories = await db.Factories.OrderBy(f => f.Name)
                .Select(f => new SelectListItem(f.Name, f.Id.ToString())).ToListAsync()
        };
        return View(vm);
    }
}
