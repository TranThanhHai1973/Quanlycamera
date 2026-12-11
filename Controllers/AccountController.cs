using System.Security.Claims;
using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Controllers;

public class AccountController(AppDbContext db, PasswordService hasher, LoginThrottle throttle, SecretProtector protector) : Controller
{
    [AllowAnonymous, HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");
        return View(new LoginVm { ReturnUrl = returnUrl });
    }

    [AllowAnonymous, HttpPost]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "?";
        var username = vm.Username.Trim();

        if (throttle.RemainingLock(ip, username) is { } left)
        {
            ModelState.AddModelError("", $"Đăng nhập sai quá nhiều lần. Thử lại sau {Math.Ceiling(left.TotalMinutes)} phút.");
            return View(vm);
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == username);
        var ok = user is not null && user.IsActive && hasher.Verify(vm.Password, user.PasswordHash);
        if (!ok)
        {
            throttle.Fail(ip, username);
            ModelState.AddModelError("", "Tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản đã bị khoá.");
            vm.Password = "";
            return View(vm);
        }

        throttle.Success(ip, username);
        user!.LastLoginAt = DateTime.Now;
        await db.SaveChangesAsync();
        await SignInAsync(user, vm.RememberMe);

        if (user.MustChangePassword) return RedirectToAction(nameof(ChangePassword));
        if (!string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl)) return LocalRedirect(vm.ReturnUrl);
        return RedirectToAction("Index", "Home");
    }

    [Authorize, HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [Authorize, HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordVm());

    [Authorize, HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var id = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.FirstAsync(u => u.Id == id);

        if (!hasher.Verify(vm.CurrentPassword, user.PasswordHash))
        {
            ModelState.AddModelError(nameof(vm.CurrentPassword), "Mật khẩu hiện tại không đúng");
            return View(vm);
        }
        if (vm.NewPassword == vm.CurrentPassword)
        {
            ModelState.AddModelError(nameof(vm.NewPassword), "Mật khẩu mới phải khác mật khẩu hiện tại");
            return View(vm);
        }

        user.PasswordHash = hasher.Hash(vm.NewPassword);
        user.MustChangePassword = false;
        user.TempPasswordProtected = protector.Protect(vm.NewPassword); // bản mã hoá để quản trị viên xem lại
        await db.SaveChangesAsync();
        await SignInAsync(user, false); // làm mới thông tin phiên

        TempData["Success"] = "Đã đổi mật khẩu.";
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous, HttpGet]
    public IActionResult Denied() => View();

    private Task SignInAsync(AppUser user, bool persistent)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("full_name", user.FullName),
            new(ClaimTypes.Role, user.Role.ToString()),
            new("must_change", user.MustChangePassword ? "1" : "0")
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        return HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties { IsPersistent = persistent });
    }
}
