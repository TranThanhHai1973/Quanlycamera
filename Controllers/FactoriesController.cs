using CameraMonitor.Data;
using CameraMonitor.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/factories")]
public class FactoriesController(AppDbContext db) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(await db.Factories.AsNoTracking()
            .Include(f => f.Nvrs).ThenInclude(n => n.Cameras)
            .OrderBy(f => f.Name).ToListAsync());

    [HttpGet("create")]
    public IActionResult Create() => View("Form", new FactoryFormVm());

    [HttpPost("create")]
    public async Task<IActionResult> Create(FactoryFormVm vm)
    {
        if (await db.Factories.AnyAsync(f => f.Name == vm.Name.Trim()))
            ModelState.AddModelError(nameof(vm.Name), "Tên nhà máy đã tồn tại");
        if (!ModelState.IsValid) return View("Form", vm);

        db.Factories.Add(new Factory { Name = vm.Name.Trim(), Address = vm.Address?.Trim(), IsActive = vm.IsActive });
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm nhà máy {vm.Name.Trim()}. Bước tiếp theo: thêm đầu ghi cho nhà máy này.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var f = await db.Factories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return NotFound();
        return View("Form", new FactoryFormVm { Id = f.Id, Name = f.Name, Address = f.Address, IsActive = f.IsActive });
    }

    [HttpPost("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, FactoryFormVm vm)
    {
        var f = await db.Factories.FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return NotFound();
        vm.Id = id;
        if (await db.Factories.AnyAsync(x => x.Id != id && x.Name == vm.Name.Trim()))
            ModelState.AddModelError(nameof(vm.Name), "Tên nhà máy đã tồn tại");
        if (!ModelState.IsValid) return View("Form", vm);

        f.Name = vm.Name.Trim();
        f.Address = vm.Address?.Trim();
        f.IsActive = vm.IsActive;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã cập nhật nhà máy {f.Name}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var f = await db.Factories.Include(x => x.Nvrs).FirstOrDefaultAsync(x => x.Id == id);
        if (f is null) return NotFound();
        if (f.Nvrs.Count > 0)
        {
            TempData["Error"] = $"Nhà máy {f.Name} còn {f.Nvrs.Count} đầu ghi. Hãy xoá hoặc chuyển các đầu ghi trước.";
            return RedirectToAction(nameof(Index));
        }
        db.Factories.Remove(f);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã xoá nhà máy {f.Name}.";
        return RedirectToAction(nameof(Index));
    }
}
