using CameraMonitor.Data;
using CameraMonitor.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/cameras")]
public class CamerasController(AppDbContext db) : Controller
{
    [HttpGet("create/{nvrId:int}")]
    public async Task<IActionResult> Create(int nvrId)
    {
        var nvr = await db.Nvrs.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nvrId);
        if (nvr is null) return NotFound();
        return View("Form", new CameraFormVm { NvrId = nvrId, NvrName = nvr.Name });
    }

    [HttpPost("create/{nvrId:int}")]
    public async Task<IActionResult> Create(int nvrId, CameraFormVm vm)
    {
        var nvr = await db.Nvrs.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nvrId);
        if (nvr is null) return NotFound();
        vm.NvrId = nvrId;
        vm.NvrName = nvr.Name;
        if (!ModelState.IsValid) return View("Form", vm);

        db.Cameras.Add(new Camera
        {
            NvrId = nvrId, Name = vm.Name.Trim(), IpAddress = vm.IpAddress.Trim(),
            Port = vm.Port, IsActive = vm.IsActive
        });
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã thêm camera {vm.Name.Trim()}.";
        return RedirectToAction("Details", "Nvrs", new { id = nvrId });
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await db.Cameras.AsNoTracking().Include(x => x.Nvr).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        return View("Form", new CameraFormVm
        {
            Id = c.Id, NvrId = c.NvrId, NvrName = c.Nvr.Name, Name = c.Name,
            IpAddress = c.IpAddress ?? "", Port = c.Port, IsActive = c.IsActive
        });
    }

    [HttpPost("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, CameraFormVm vm)
    {
        var c = await db.Cameras.Include(x => x.Nvr).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        vm.Id = id;
        vm.NvrId = c.NvrId;
        vm.NvrName = c.Nvr.Name;
        if (!ModelState.IsValid) return View("Form", vm);

        c.Name = vm.Name.Trim();
        c.IpAddress = vm.IpAddress.Trim();
        c.Port = vm.Port;
        c.IsActive = vm.IsActive;
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã cập nhật camera {c.Name}.";
        return RedirectToAction("Details", "Nvrs", new { id = c.NvrId });
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await db.Cameras.FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        var nvrId = c.NvrId;
        db.Cameras.Remove(c);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã xoá camera {c.Name} và lịch sử lỗi của nó.";
        return RedirectToAction("Details", "Nvrs", new { id = nvrId });
    }

    /// <summary>Nhập hàng loạt: mỗi dòng "Tên camera ; IP ; Cổng (tuỳ chọn)". Dán trực tiếp từ Excel (tab) cũng được.</summary>
    [HttpGet("bulk/{nvrId:int}")]
    public async Task<IActionResult> Bulk(int nvrId)
    {
        var nvr = await db.Nvrs.AsNoTracking().FirstOrDefaultAsync(n => n.Id == nvrId);
        if (nvr is null) return NotFound();
        ViewBag.NvrId = nvrId;
        ViewBag.NvrName = nvr.Name;
        return View(model: "");
    }

    [HttpPost("bulk/{nvrId:int}")]
    public async Task<IActionResult> Bulk(int nvrId, string? lines)
    {
        var nvr = await db.Nvrs.Include(n => n.Cameras).FirstOrDefaultAsync(n => n.Id == nvrId);
        if (nvr is null) return NotFound();
        ViewBag.NvrId = nvrId;
        ViewBag.NvrName = nvr.Name;

        var existing = nvr.Cameras.Select(c => $"{(c.IpAddress ?? "").ToLowerInvariant()}:{c.Port ?? 554}").ToHashSet();
        int added = 0, skipped = 0;
        var errors = new List<string>();
        var n = 0;

        foreach (var raw in (lines ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            n++;
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var parts = line.Split(new[] { '\t', ';', ',' }, StringSplitOptions.TrimEntries);
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
            {
                errors.Add($"Dòng {n}: cần ít nhất “Tên ; IP”.");
                continue;
            }
            int? port = 554;
            if (parts.Length >= 3 && !string.IsNullOrWhiteSpace(parts[2]))
            {
                if (!int.TryParse(parts[2], out var p) || p is < 1 or > 65535)
                {
                    errors.Add($"Dòng {n}: cổng không hợp lệ.");
                    continue;
                }
                port = p;
            }
            var ip = parts[1];
            if (!existing.Add($"{ip.ToLowerInvariant()}:{port}")) { skipped++; continue; }

            nvr.Cameras.Add(new Camera
            {
                NvrId = nvrId, Name = parts[0][..Math.Min(parts[0].Length, 200)],
                IpAddress = ip[..Math.Min(ip.Length, 100)], Port = port, IsActive = true
            });
            added++;
        }

        if (added > 0) await db.SaveChangesAsync();

        if (errors.Count > 0)
        {
            ViewBag.Errors = errors.Take(10).ToList();
            ViewBag.Summary = $"Đã thêm {added} camera, bỏ qua {skipped} dòng trùng IP và cổng, {errors.Count} dòng lỗi.";
            return View(model: lines);
        }

        TempData["Success"] = $"Đã thêm {added} camera" + (skipped > 0 ? $", bỏ qua {skipped} dòng trùng IP và cổng." : ".");
        return RedirectToAction("Details", "Nvrs", new { id = nvrId });
    }
}
