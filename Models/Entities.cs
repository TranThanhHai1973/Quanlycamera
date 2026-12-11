using System.ComponentModel.DataAnnotations;

namespace CameraMonitor.Models;

public enum UserRole { User = 0, Admin = 1 }

public enum CameraStatus { Unknown = 0, Up = 1, Suspect = 2, Down = 3 }

public enum NvrStatus { Unknown = 0, Up = 1, Down = 2 }

public enum NvrType
{
    /// <summary>Kiểm tra từng camera bằng kết nối TCP (cổng RTSP 554). Camera nhập tay.</summary>
    TcpProbe = 0,
    /// <summary>Đọc danh sách + trạng thái kênh từ đầu ghi Hikvision qua ISAPI.</summary>
    HikvisionIsapi = 1
}

public class AppUser
{
    public int Id { get; set; }
    [MaxLength(50)] public string Username { get; set; } = "";
    [MaxLength(100)] public string FullName { get; set; } = "";
    [MaxLength(300)] public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.User;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    /// <summary>Bản mã hoá (xem lại được) của mật khẩu hiện tại, để quản trị viên xem. Cập nhật mỗi khi đặt/đổi mật khẩu.</summary>
    [MaxLength(500)] public string? TempPasswordProtected { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }
}

public class Factory
{
    public int Id { get; set; }
    [MaxLength(150)] public string Name { get; set; } = "";
    [MaxLength(300)] public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Nvr> Nvrs { get; set; } = new();
}

public class Nvr
{
    public int Id { get; set; }
    public int FactoryId { get; set; }
    public Factory Factory { get; set; } = null!;
    [MaxLength(150)] public string Name { get; set; } = "";
    public NvrType Type { get; set; } = NvrType.TcpProbe;
    [MaxLength(200)] public string Host { get; set; } = "";
    public int? Port { get; set; }
    public bool UseHttps { get; set; }
    [MaxLength(100)] public string? Username { get; set; }
    /// <summary>Mật khẩu đầu ghi, đã mã hoá bằng Data Protection.</summary>
    [MaxLength(1000)] public string? PasswordProtected { get; set; }
    public bool MonitoringEnabled { get; set; } = true;

    public NvrStatus Status { get; set; } = NvrStatus.Unknown;
    public int FailCount { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? LastStatusChangeAt { get; set; }
    [MaxLength(500)] public string? LastError { get; set; }
    public DateTime? LastNotifiedAt { get; set; }
    public int NotifyCount { get; set; }

    public List<Camera> Cameras { get; set; } = new();
}

public class Camera
{
    public int Id { get; set; }
    public int NvrId { get; set; }
    public Nvr Nvr { get; set; } = null!;
    /// <summary>Mã kênh trên đầu ghi (dùng khi đồng bộ tự động).</summary>
    [MaxLength(100)] public string? ChannelKey { get; set; }
    [MaxLength(200)] public string Name { get; set; } = "";
    [MaxLength(100)] public string? IpAddress { get; set; }
    public int? Port { get; set; }
    public bool IsActive { get; set; } = true;

    public CameraStatus Status { get; set; } = CameraStatus.Unknown;
    public int FailCount { get; set; }
    public DateTime? FirstFailAt { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public DateTime? LastStatusChangeAt { get; set; }
}

public class Incident
{
    public int Id { get; set; }
    public int CameraId { get; set; }
    public Camera Camera { get; set; } = null!;
    public DateTime StartedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public DateTime? LastNotifiedAt { get; set; }
    /// <summary>Số thư đã gửi cho sự cố này.</summary>
    public int NotifyCount { get; set; }
}

/// <summary>Quy tắc gửi thư cảnh báo do admin đặt trên web (1 dòng, Id = 1).</summary>
public class AlertSetting
{
    public int Id { get; set; } = 1;
    /// <summary>Số thư tối đa cho mỗi lần camera mất kết nối. 0 = không giới hạn (nhắc đến khi có tín hiệu lại).</summary>
    public int MaxMailsPerIncident { get; set; } = 1;
    /// <summary>Số ngày giữa hai thư (tối thiểu 1).</summary>
    public int ResendIntervalDays { get; set; } = 1;
    /// <summary>Các khung giờ gửi thư trong ngày, dạng "08:00,16:30". Trống = không dùng khung giờ.</summary>
    [MaxLength(200)] public string? SendTimes { get; set; }
    /// <summary>Khi dùng khung giờ: có gửi thêm một thư ngay lúc phát hiện mất hay không.</summary>
    public bool NotifyImmediately { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Chu kỳ kiểm tra/đồng bộ đầu ghi do admin đặt trên web (1 dòng, Id = 1).</summary>
public class MonitorSetting
{
    public int Id { get; set; } = 1;
    /// <summary>Cứ bao nhiêu phút kiểm tra và đồng bộ lại tất cả đầu ghi.</summary>
    public int IntervalMinutes { get; set; } = 5;
    /// <summary>Số lần kiểm tra lỗi liên tiếp mới coi là mất kết nối.</summary>
    public int ConfirmFailures { get; set; } = 2;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Chữ trong thư cảnh báo do admin soạn trên web (1 dòng, Id = 1). Trống = dùng mặc định.</summary>
public class MailTemplate
{
    public int Id { get; set; } = 1;
    [MaxLength(300)] public string? Subject { get; set; }
    [MaxLength(200)] public string? Heading { get; set; }
    [MaxLength(2000)] public string? Intro { get; set; }
    [MaxLength(2000)] public string? Footer { get; set; }
    [MaxLength(100)] public string? ButtonText { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class AlertRecipient
{
    public int Id { get; set; }
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(100)] public string? Name { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Cấu hình máy chủ email do admin nhập trên web (1 dòng, Id = 1). Có dữ liệu thì dùng thay cho mục Smtp trong appsettings.json.</summary>
public class MailSetting
{
    public int Id { get; set; } = 1;
    [MaxLength(200)] public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    [MaxLength(200)] public string? Username { get; set; }
    /// <summary>Mật khẩu đã mã hoá (Data Protection).</summary>
    public string? PasswordProtected { get; set; }
    [MaxLength(200)] public string FromAddress { get; set; } = "";
    [MaxLength(100)] public string FromName { get; set; } = "Camera Monitor";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public class NotificationLog
{
    public int Id { get; set; }
    public DateTime SentAt { get; set; } = DateTime.Now;
    [MaxLength(50)] public string Kind { get; set; } = "";
    [MaxLength(300)] public string Subject { get; set; } = "";
    [MaxLength(2000)] public string Recipients { get; set; } = "";
    public bool Success { get; set; }
    [MaxLength(1000)] public string? Error { get; set; }
}
