using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/nvrs")]
public class NvrsController(AppDbContext db, SecretProtector protector) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(await db.Nvrs.AsNoTracking()
            .Include(n => n.Factory).Include(n => n.Cameras)
            .OrderBy(n => n.Factory.Name).ThenBy(n => n.Name).ToListAsync());

    [HttpGet("details/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var n = await db.Nvrs.AsNoTracking()
            .Include(x => x.Factory).Include(x => x.Cameras)
            .FirstOrDefaultAsync(x => x.Id == id);
        return n is null ? NotFound() : View(n);
    }

    [HttpGet("create")]
    public async Task<IActionResult> Create()
    {
        var vm = new NvrFormVm { Factories = await FactoryOptionsAsync() };
        if (vm.Factories.Count == 0)
        {
            TempData["Error"] = "Chưa có nhà máy nào. Hãy thêm nhà máy trước, sau đó mới thêm đầu ghi.";
            return RedirectToAction("Create", "Factories");
        }
        return View("Form", vm);
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create(NvrFormVm vm)
    {
        vm.Factories = await FactoryOptionsAsync();
        Validate(vm, isCreate: true);
        if (!ModelState.IsValid) return View("Form", vm);

        var nvr = new Nvr();
        Apply(nvr, vm);
        db.Nvrs.Add(nvr);
        await db.SaveChangesAsync();
        TempData["Success"] = nvr.Type == NvrType.HikvisionIsapi
            ? $"Đã thêm đầu ghi {nvr.Name}. Bấm “Kiểm tra kết nối” rồi “Đồng bộ camera”."
            : $"Đã thêm đầu ghi {nvr.Name}. Hãy thêm các camera cần giám sát.";
        return RedirectToAction(nameof(Details), new { id = nvr.Id });
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var n = await db.Nvrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (n is null) return NotFound();
        return View("Form", new NvrFormVm
        {
            Id = n.Id, FactoryId = n.FactoryId, Name = n.Name, Type = n.Type, Host = n.Host, Port = n.Port,
            UseHttps = n.UseHttps, Username = n.Username, MonitoringEnabled = n.MonitoringEnabled,
            HasPassword = !string.IsNullOrEmpty(n.PasswordProtected),
            Factories = await FactoryOptionsAsync()
        });
    }

    [HttpPost("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, NvrFormVm vm)
    {
        var nvr = await db.Nvrs.FirstOrDefaultAsync(x => x.Id == id);
        if (nvr is null) return NotFound();
        vm.Id = id;
        vm.Factories = await FactoryOptionsAsync();
        vm.HasPassword = !string.IsNullOrEmpty(nvr.PasswordProtected);
        Validate(vm, isCreate: false, hasExistingPassword: vm.HasPassword);
        if (!ModelState.IsValid) return View("Form", vm);

        Apply(nvr, vm);
        nvr.FailCount = 0;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã cập nhật đầu ghi {nvr.Name}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var n = await db.Nvrs.FirstOrDefaultAsync(x => x.Id == id);
        if (n is null) return NotFound();
        db.Nvrs.Remove(n);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã xoá đầu ghi {n.Name} cùng các camera và lịch sử lỗi của nó.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("test/{id:int}")]
    public async Task<IActionResult> Test(int id, [FromServices] MonitorEngine engine, CancellationToken ct)
    {
        var (ok, msg) = await engine.TestAsync(id, ct);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("sync/{id:int}")]
    public async Task<IActionResult> Sync(int id, [FromServices] MonitorEngine engine, CancellationToken ct)
    {
        var (ok, msg) = await engine.SyncCamerasAsync(id, ct);
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<List<SelectListItem>> FactoryOptionsAsync() =>
        await db.Factories.OrderBy(f => f.Name)
            .Select(f => new SelectListItem(f.Name, f.Id.ToString())).ToListAsync();

    private void Validate(NvrFormVm vm, bool isCreate, bool hasExistingPassword = false)
    {
        if (vm.Type == NvrType.HikvisionIsapi)
        {
            if (string.IsNullOrWhiteSpace(vm.Username))
                ModelState.AddModelError(nameof(vm.Username), "Nhập tài khoản đầu ghi");
            if (string.IsNullOrWhiteSpace(vm.Password) && (isCreate || !hasExistingPassword))
                ModelState.AddModelError(nameof(vm.Password), "Nhập mật khẩu đầu ghi");
        }
    }

    private void Apply(Nvr nvr, NvrFormVm vm)
    {
        nvr.FactoryId = vm.FactoryId!.Value;
        nvr.Name = vm.Name.Trim();
        nvr.Type = vm.Type;
        nvr.Host = vm.Host.Trim();
        nvr.Port = vm.Port;
        nvr.UseHttps = vm.UseHttps;
        nvr.Username = string.IsNullOrWhiteSpace(vm.Username) ? null : vm.Username.Trim();
        nvr.MonitoringEnabled = vm.MonitoringEnabled;
        if (!string.IsNullOrEmpty(vm.Password))
            nvr.PasswordProtected = protector.Protect(vm.Password);
    }
}
