using System.Security.Claims;
using CameraMonitor.Data;
using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.Configure<MonitoringOptions>(builder.Configuration.GetSection("Monitoring"));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection("Security"));

// Khoá mã hoá mật khẩu đầu ghi: lưu cạnh ứng dụng. Mất thư mục này thì phải nhập lại mật khẩu đầu ghi.
var keysDir = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
Directory.CreateDirectory(keysDir);
var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("CameraMonitor")
    .PersistKeysToFileSystem(new DirectoryInfo(keysDir));
// Trên Windows: mã hoá thêm file khoá bằng DPAPI (gắn với máy này, không phụ thuộc tài khoản chạy dịch vụ).
if (OperatingSystem.IsWindows()) dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);

builder.Services.AddSingleton<PasswordService>();
builder.Services.AddSingleton<SecretProtector>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddScoped<MailService>();
builder.Services.AddScoped<MonitorEngine>();
builder.Services.AddHostedService<MonitoringService>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Denied";
        o.Cookie.Name = "CameraMonitor.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = async ctx =>
        {
            // Đổi quyền / khoá tài khoản có hiệu lực ngay, không cần chờ hết phiên.
            var idClaim = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var id))
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync();
                return;
            }
            var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
            var roleClaim = ctx.Principal?.FindFirstValue(ClaimTypes.Role);
            if (user is null || !user.IsActive || user.Role.ToString() != roleClaim)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync();
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    // EnsureCreated không thêm bảng mới vào CSDL đã có: tự tạo bảng cấu hình email nếu thiếu.
    await db.Database.ExecuteSqlRawAsync(@"
IF OBJECT_ID(N'dbo.MailSettings', N'U') IS NULL
CREATE TABLE dbo.MailSettings (
    Id int NOT NULL CONSTRAINT PK_MailSettings PRIMARY KEY,
    Host nvarchar(200) NOT NULL,
    Port int NOT NULL,
    EnableSsl bit NOT NULL,
    Username nvarchar(200) NULL,
    PasswordProtected nvarchar(max) NULL,
    FromAddress nvarchar(200) NOT NULL,
    FromName nvarchar(100) NOT NULL,
    UpdatedAt datetime2 NOT NULL
);
IF OBJECT_ID(N'dbo.AlertSettings', N'U') IS NULL
CREATE TABLE dbo.AlertSettings (
    Id int NOT NULL CONSTRAINT PK_AlertSettings PRIMARY KEY,
    MaxMailsPerIncident int NOT NULL,
    ResendIntervalDays int NOT NULL,
    UpdatedAt datetime2 NOT NULL
);
IF OBJECT_ID(N'dbo.MonitorSettings', N'U') IS NULL
CREATE TABLE dbo.MonitorSettings (
    Id int NOT NULL CONSTRAINT PK_MonitorSettings PRIMARY KEY,
    IntervalMinutes int NOT NULL,
    ConfirmFailures int NOT NULL,
    UpdatedAt datetime2 NOT NULL
);
IF OBJECT_ID(N'dbo.MailTemplates', N'U') IS NULL
CREATE TABLE dbo.MailTemplates (
    Id int NOT NULL CONSTRAINT PK_MailTemplates PRIMARY KEY,
    Subject nvarchar(300) NULL,
    Heading nvarchar(200) NULL,
    Intro nvarchar(2000) NULL,
    Footer nvarchar(2000) NULL,
    ButtonText nvarchar(100) NULL,
    UpdatedAt datetime2 NOT NULL
);
IF COL_LENGTH(N'dbo.Users', N'TempPasswordProtected') IS NULL
    ALTER TABLE dbo.Users ADD TempPasswordProtected nvarchar(500) NULL;
IF COL_LENGTH(N'dbo.AlertSettings', N'SendTimes') IS NULL
    ALTER TABLE dbo.AlertSettings ADD SendTimes nvarchar(200) NULL;
IF COL_LENGTH(N'dbo.AlertSettings', N'NotifyImmediately') IS NULL
    ALTER TABLE dbo.AlertSettings ADD NotifyImmediately bit NOT NULL CONSTRAINT DF_AlertSettings_NotifyImmediately DEFAULT 1;
IF COL_LENGTH(N'dbo.Incidents', N'NotifyCount') IS NULL
    ALTER TABLE dbo.Incidents ADD NotifyCount int NOT NULL CONSTRAINT DF_Incidents_NotifyCount DEFAULT 0;
IF COL_LENGTH(N'dbo.Nvrs', N'NotifyCount') IS NULL
    ALTER TABLE dbo.Nvrs ADD NotifyCount int NOT NULL CONSTRAINT DF_Nvrs_NotifyCount DEFAULT 0;");
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

app.UseMiddleware<LanOnlyMiddleware>();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();

// Tài khoản bị buộc đổi mật khẩu (mới tạo / vừa được admin đặt lại) phải đổi trước khi dùng.
app.Use(async (ctx, next) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true &&
        ctx.User.FindFirstValue("must_change") == "1")
    {
        var path = ctx.Request.Path;
        var allowed = path.StartsWithSegments("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase)
                      || path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)
                      || path.StartsWithSegments("/css") || path.StartsWithSegments("/js");
        if (!allowed)
        {
            ctx.Response.Redirect("/Account/ChangePassword");
            return;
        }
    }
    await next();
});

app.UseAuthorization();
app.MapDefaultControllerRoute();

app.Run();
