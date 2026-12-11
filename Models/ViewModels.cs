using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CameraMonitor.Models;

public class LoginVm
{
    [Required(ErrorMessage = "Nhập tên đăng nhập")] public string Username { get; set; } = "";
    [Required(ErrorMessage = "Nhập mật khẩu"), DataType(DataType.Password)] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public class ChangePasswordVm
{
    [Required(ErrorMessage = "Nhập mật khẩu hiện tại"), DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Nhập mật khẩu mới"), DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu mới tối thiểu 8 ký tự")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Nhập lại mật khẩu mới"), DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Mật khẩu nhập lại không khớp")]
    public string ConfirmPassword { get; set; } = "";
}

public class UserFormVm
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Nhập tên đăng nhập"), StringLength(50)]
    [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Chỉ dùng chữ không dấu, số, dấu . _ -")]
    public string Username { get; set; } = "";

    [Required(ErrorMessage = "Nhập họ tên"), StringLength(100)]
    public string FullName { get; set; } = "";

    public UserRole Role { get; set; } = UserRole.User;
    public bool IsActive { get; set; } = true;

    [DataType(DataType.Password), StringLength(100, MinimumLength = 8, ErrorMessage = "Mật khẩu tối thiểu 8 ký tự")]
    public string? Password { get; set; }
}

public class FactoryFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Nhập tên nhà máy"), StringLength(150)] public string Name { get; set; } = "";
    [StringLength(300)] public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
}

public class NvrFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Chọn nhà máy")] public int? FactoryId { get; set; }
    [Required(ErrorMessage = "Nhập tên đầu ghi"), StringLength(150)] public string Name { get; set; } = "";
    public NvrType Type { get; set; } = NvrType.TcpProbe;
    [Required(ErrorMessage = "Nhập địa chỉ IP hoặc tên máy"), StringLength(200)] public string Host { get; set; } = "";
    [Range(1, 65535, ErrorMessage = "Cổng từ 1 đến 65535")] public int? Port { get; set; }
    public bool UseHttps { get; set; }
    [StringLength(100)] public string? Username { get; set; }
    [DataType(DataType.Password), StringLength(200)] public string? Password { get; set; }
    public bool MonitoringEnabled { get; set; } = true;
    public bool HasPassword { get; set; }
    public List<SelectListItem> Factories { get; set; } = new();
}

public class CameraFormVm
{
    public int Id { get; set; }
    public int NvrId { get; set; }
    public string NvrName { get; set; } = "";
    [Required(ErrorMessage = "Nhập tên camera"), StringLength(200)] public string Name { get; set; } = "";
    [Required(ErrorMessage = "Nhập địa chỉ IP"), StringLength(100)] public string IpAddress { get; set; } = "";
    [Range(1, 65535, ErrorMessage = "Cổng từ 1 đến 65535")] public int? Port { get; set; } = 554;
    public bool IsActive { get; set; } = true;
}

public class RecipientFormVm
{
    [Required(ErrorMessage = "Nhập email"), EmailAddress(ErrorMessage = "Email không hợp lệ"), StringLength(200)]
    public string Email { get; set; } = "";
    [StringLength(100)] public string? Name { get; set; }
}

public class AlertSettingsVm
{
    [Range(0, 1000, ErrorMessage = "Nhập từ 0 đến 1000 (0 = không giới hạn)")]
    public int MaxMails { get; set; } = 1;
    [Range(1, 365, ErrorMessage = "Số ngày từ 1 đến 365")]
    public int IntervalDays { get; set; } = 1;
    /// <summary>Bật chế độ gửi theo khung giờ cố định trong ngày.</summary>
    public bool UseSlots { get; set; }
    /// <summary>Các khung giờ dạng HH:mm.</summary>
    public List<string> Times { get; set; } = new();
    public bool NotifyImmediately { get; set; } = true;
    public bool Saved { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class SyncSettingsVm
{
    [Range(1, 60, ErrorMessage = "Chu kỳ từ 1 đến 60 phút")]
    public int IntervalMinutes { get; set; } = 5;
    [Range(1, 10, ErrorMessage = "Từ 1 đến 10 lần")]
    public int ConfirmFailures { get; set; } = 2;
    public bool Saved { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? LastCheck { get; set; }
    public int NvrCount { get; set; }
}

public class MailTemplateVm
{
    [Required(ErrorMessage = "Nhập tiêu đề thư"), StringLength(300)]
    public string Subject { get; set; } = "";
    [Required(ErrorMessage = "Nhập tiêu đề trong thư"), StringLength(200)]
    public string Heading { get; set; } = "";
    [StringLength(2000)] public string? Intro { get; set; }
    [StringLength(2000)] public string? Footer { get; set; }
    [Required(ErrorMessage = "Nhập chữ trên nút"), StringLength(100)]
    public string ButtonText { get; set; } = "";
    public bool Saved { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string PreviewSubject { get; set; } = "";
    public string PreviewHtml { get; set; } = "";
}

public class MailSettingsVm
{
    [Required(ErrorMessage = "Nhập địa chỉ máy chủ SMTP"), StringLength(200)]
    public string Host { get; set; } = "";
    [Range(1, 65535, ErrorMessage = "Cổng từ 1 đến 65535")]
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    [StringLength(200)] public string? Username { get; set; }
    [StringLength(200)] public string? Password { get; set; }
    public bool HasPassword { get; set; }
    [EmailAddress(ErrorMessage = "Email không hợp lệ"), StringLength(200)]
    public string? FromAddress { get; set; } = "";
    [StringLength(100)] public string FromName { get; set; } = "Camera Monitor";
    public string Source { get; set; } = "";
    public DateTime? UpdatedAt { get; set; }
}

public class DownRow
{
    public Camera Camera { get; set; } = null!;
    public Nvr Nvr { get; set; } = null!;
    public Factory Factory { get; set; } = null!;
}

public class DashboardVm
{
    public List<Factory> Factories { get; set; } = new();
    public List<DownRow> DownList { get; set; } = new();
    public int Total { get; set; }
    public int Up { get; set; }
    public int Down { get; set; }
    public int Suspect { get; set; }
    public int Unknown { get; set; }
    public DateTime? LastCheck { get; set; }
}

public class IncidentsVm
{
    public List<Incident> Items { get; set; } = new();
    public int Page { get; set; }
    public int TotalPages { get; set; }
    public int Total { get; set; }
    public int? FactoryId { get; set; }
    public string? State { get; set; }
    public string? Q { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public List<SelectListItem> Factories { get; set; } = new();
}
