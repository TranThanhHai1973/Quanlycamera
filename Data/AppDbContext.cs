using CameraMonitor.Models;
using CameraMonitor.Services;
using Microsoft.EntityFrameworkCore;

namespace CameraMonitor.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Factory> Factories => Set<Factory>();
    public DbSet<Nvr> Nvrs => Set<Nvr>();
    public DbSet<Camera> Cameras => Set<Camera>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<AlertRecipient> AlertRecipients => Set<AlertRecipient>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<MailSetting> MailSettings => Set<MailSetting>();
    public DbSet<AlertSetting> AlertSettings => Set<AlertSetting>();
    public DbSet<MailTemplate> MailTemplates => Set<MailTemplate>();
    public DbSet<MonitorSetting> MonitorSettings => Set<MonitorSetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>().HasIndex(u => u.Username).IsUnique();
        b.Entity<AlertRecipient>().HasIndex(r => r.Email).IsUnique();

        b.Entity<Nvr>()
            .HasOne(n => n.Factory).WithMany(f => f.Nvrs)
            .HasForeignKey(n => n.FactoryId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Entity<Camera>()
            .HasOne(c => c.Nvr).WithMany(n => n.Cameras)
            .HasForeignKey(c => c.NvrId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<Incident>()
            .HasOne(i => i.Camera).WithMany()
            .HasForeignKey(i => i.CameraId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Entity<Incident>().HasIndex(i => new { i.CameraId, i.ResolvedAt });
        b.Entity<Incident>().HasIndex(i => i.StartedAt);
        b.Entity<NotificationLog>().HasIndex(n => n.SentAt);
        b.Entity<MailSetting>().Property(m => m.Id).ValueGeneratedNever();
        b.Entity<AlertSetting>().Property(m => m.Id).ValueGeneratedNever();
        b.Entity<MailTemplate>().Property(m => m.Id).ValueGeneratedNever();
        b.Entity<MonitorSetting>().Property(m => m.Id).ValueGeneratedNever();
    }
}

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var cfg = sp.GetRequiredService<IConfiguration>();
        var hasher = sp.GetRequiredService<PasswordService>();

        if (await db.Users.AnyAsync()) return;

        var username = cfg["SeedAdmin:Username"] ?? "admin";
        var password = cfg["SeedAdmin:Password"];
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Thiếu SeedAdmin:Password trong appsettings.json để tạo tài khoản admin đầu tiên.");

        db.Users.Add(new AppUser
        {
            Username = username,
            FullName = cfg["SeedAdmin:FullName"] ?? "Quản trị viên",
            PasswordHash = hasher.Hash(password),
            Role = UserRole.Admin,
            IsActive = true,
            MustChangePassword = true
        });
        await db.SaveChangesAsync();
    }
}
