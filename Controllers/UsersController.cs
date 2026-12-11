using System.Security.Claims;
using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

[Authorize(Roles = "Admin"), Route("admin/users")]
public class UsersController(AppDbContext db, PasswordService hasher, SecretProtector protector) : Controller
{
    private int CurrentId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        ViewBag.CurrentId = CurrentId;
        return View(await db.Users.AsNoTracking().OrderBy(u => u.Username).ToListAsync());
    }

    [HttpGet("create")]
    public IActionResult Create() => View("Form", new UserFormVm());

    [HttpPost("create")]
    public async Task<IActionResult> Create(UserFormVm vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Password))
            ModelState.AddModelError(nameof(vm.Password), "Nhập mật khẩu cho tài khoản mới");
        if (await db.Users.AnyAsync(u => u.Username == vm.Username))
            ModelState.AddModelError(nameof(vm.Username), "Tên đăng nhập đã tồn tại");
        if (!ModelState.IsValid) return View("Form", vm);

        db.Users.Add(new AppUser
        {
            Username = vm.Username.Trim(),
            FullName = vm.FullName.Trim(),
            Role = vm.Role,
            IsActive = vm.IsActive,
            PasswordHash = hasher.Hash(vm.Password!),
            MustChangePassword = true,
            TempPasswordProtected = protector.Protect(vm.Password!)
        });
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã tạo tài khoản {vm.Username}. Người dùng sẽ phải đổi mật khẩu ở lần đăng nhập đầu tiên.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        ViewBag.IsSelf = u.Id == CurrentId;
        return View("Form", new UserFormVm { Id = u.Id, Username = u.Username, FullName = u.FullName, Role = u.Role, IsActive = u.IsActive });
    }

    [HttpPost("edit/{id:int}")]
    public async Task<IActionResult> Edit(int id, UserFormVm vm)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        var isSelf = u.Id == CurrentId;
        ViewBag.IsSelf = isSelf;
        vm.Id = id;
        vm.Username = u.Username; // không đổi tên đăng nhập
        ModelState.Remove(nameof(vm.Username));

        if (isSelf && (vm.Role != u.Role || !vm.IsActive))
            ModelState.AddModelError("", "Không thể tự hạ quyền hoặc khoá chính tài khoản đang đăng nhập.");
        else if (u.Role == UserRole.Admin && u.IsActive && (vm.Role != UserRole.Admin || !vm.IsActive)
                 && !await db.Users.AnyAsync(x => x.Id != id && x.Role == UserRole.Admin && x.IsActive))
            ModelState.AddModelError("", "Phải còn ít nhất một quản trị viên đang hoạt động.");

        if (!ModelState.IsValid) return View("Form", vm);

        u.FullName = vm.FullName.Trim();
        u.Role = vm.Role;
        u.IsActive = vm.IsActive;
        var passwordReset = !string.IsNullOrWhiteSpace(vm.Password);
        if (passwordReset)
        {
            u.PasswordHash = hasher.Hash(vm.Password!);
            u.MustChangePassword = true;
            u.TempPasswordProtected = protector.Protect(vm.Password!);
        }
        await db.SaveChangesAsync();
        TempData["Success"] = passwordReset
            ? $"Đã cập nhật {u.Username} và đặt lại mật khẩu (người dùng phải đổi khi đăng nhập)."
            : $"Đã cập nhật {u.Username}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("delete/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var u = await db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        if (u.Id == CurrentId)
        {
            TempData["Error"] = "Không thể xoá chính tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Index));
        }
        if (u.Role == UserRole.Admin && u.IsActive
            && !await db.Users.AnyAsync(x => x.Id != id && x.Role == UserRole.Admin && x.IsActive))
        {
            TempData["Error"] = "Phải còn ít nhất một quản trị viên đang hoạt động.";
            return RedirectToAction(nameof(Index));
        }
        db.Users.Remove(u);
        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã xoá tài khoản {u.Username}.";
        return RedirectToAction(nameof(Index));
    }
}
