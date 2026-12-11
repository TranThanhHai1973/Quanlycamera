using System.Text;
using CameraMonitor.Models;

namespace CameraMonitor.Services;

public record DownAlert(Incident Incident, Camera Camera, Nvr Nvr, bool IsNew);

/// <summary>Chữ trong thư cảnh báo (admin sửa được). Bảng danh sách camera/đầu ghi vẫn do hệ thống tự tạo.</summary>
public record MailTexts(string Subject, string Heading, string Intro, string Footer, string ButtonText)
{
    public static readonly MailTexts Default = new(
        Subject: "[Camera Monitor] {tomTat}",
        Heading: "Cảnh báo camera",
        Intro: "Thời điểm: {thoiGian}",
        Footer: "",
        ButtonText: "Mở trang giám sát");

    public static MailTexts From(MailTemplate? row) => row is null ? Default : new(
        Pick(row.Subject, Default.Subject), Pick(row.Heading, Default.Heading),
        row.Intro ?? Default.Intro, row.Footer ?? Default.Footer, Pick(row.ButtonText, Default.ButtonText));

    private static string Pick(string? v, string d) => string.IsNullOrWhiteSpace(v) ? d : v.Trim();
}

public static class MailComposer
{
    /// <summary>Các biến dùng được trong chữ của thư.</summary>
    public const string Placeholders = "{tomTat} {soCamera} {soDauGhi} {thoiGian}";

    // Chỉ thoát 4 ký tự đặc biệt của HTML; giữ nguyên chữ có dấu tiếng Việt.
    private static string E(string? s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private static string Fill(string text, string summary, int cams, int nvrs, DateTime now) =>
        text.Replace("{tomTat}", summary).Replace("{soCamera}", cams.ToString())
            .Replace("{soDauGhi}", nvrs.ToString()).Replace("{thoiGian}", now.ToString("HH:mm dd/MM/yyyy"));

    public static (string Subject, string Html) Build(
        MailTexts t, IReadOnlyList<DownAlert> downs, IReadOnlyList<Nvr> nvrs, DateTime now, string? publicUrl)
    {
        var parts = new List<string>();
        if (downs.Count > 0) parts.Add($"{downs.Count} camera mất kết nối");
        if (nvrs.Count > 0) parts.Add($"{nvrs.Count} đầu ghi không truy cập được");
        var summary = string.Join(", ", parts);

        string F(string s) => Fill(s, summary, downs.Count, nvrs.Count, now);
        string Para(string s) => E(F(s)).Replace("\r\n", "\n").Replace("\n", "<br>");

        var subject = F(t.Subject).Replace("\r", " ").Replace("\n", " ").Trim();
        if (subject.Length > 200) subject = subject[..200];

        var sb = new StringBuilder();
        sb.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;color:#0F1B33;max-width:720px\">");
        sb.Append($"<h2 style=\"margin:0 0 4px\">{E(F(t.Heading))}</h2>");
        if (!string.IsNullOrWhiteSpace(t.Intro))
            sb.Append($"<p style=\"margin:0 0 16px;color:#55637A\">{Para(t.Intro)}</p>");

        if (nvrs.Count > 0)
        {
            sb.Append("<h3 style=\"color:#F04438\">Đầu ghi không truy cập được</h3>");
            sb.Append("<table style=\"border-collapse:collapse;width:100%\">");
            sb.Append("<tr style=\"background:#F2F5FA;text-align:left\"><th style=\"padding:8px\">Nhà máy</th><th style=\"padding:8px\">Đầu ghi</th><th style=\"padding:8px\">Địa chỉ</th><th style=\"padding:8px\">Lỗi</th></tr>");
            foreach (var n in nvrs)
                sb.Append($"<tr><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(n.Factory.Name)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(n.Name)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(n.Host)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(n.LastError)}</td></tr>");
            sb.Append("</table><p style=\"color:#55637A\">Khi đầu ghi mất kết nối, trạng thái các camera của nó là “không xác định” và không gửi riêng từng camera.</p>");
        }

        if (downs.Count > 0)
        {
            sb.Append("<h3 style=\"color:#F04438\">Camera mất kết nối</h3>");
            sb.Append("<table style=\"border-collapse:collapse;width:100%\">");
            sb.Append("<tr style=\"background:#F2F5FA;text-align:left\"><th style=\"padding:8px\">Nhà máy</th><th style=\"padding:8px\">Đầu ghi</th><th style=\"padding:8px\">Camera</th><th style=\"padding:8px\">Địa chỉ IP</th><th style=\"padding:8px\">Mất từ</th><th style=\"padding:8px\">Loại</th></tr>");
            foreach (var a in downs.OrderBy(a => a.Nvr.Factory.Name).ThenBy(a => a.Nvr.Name).ThenBy(a => a.Camera.Name))
                sb.Append($"<tr><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(a.Nvr.Factory.Name)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(a.Nvr.Name)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\"><b>{E(a.Camera.Name)}</b></td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{E(a.Camera.IpAddress)}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{a.Incident.StartedAt:HH:mm dd/MM/yyyy}</td><td style=\"padding:8px;border-top:1px solid #E8EDF5\">{(a.IsNew ? "Mới" : "Nhắc lại")}</td></tr>");
            sb.Append("</table>");
        }

        if (!string.IsNullOrWhiteSpace(t.Footer))
            sb.Append($"<p style=\"margin-top:16px\">{Para(t.Footer)}</p>");

        if (!string.IsNullOrWhiteSpace(publicUrl))
            sb.Append($"<p style=\"margin-top:20px\"><a href=\"{E(publicUrl)}\" style=\"background:#2F6BFF;color:#fff;padding:10px 18px;border-radius:10px;text-decoration:none\">{E(F(t.ButtonText))}</a></p>");

        sb.Append("</div>");
        return (subject, sb.ToString());
    }

    /// <summary>Thư mẫu với dữ liệu giả, để xem trước và gửi thử.</summary>
    public static (string Subject, string Html) BuildSample(MailTexts t, string? publicUrl)
    {
        var now = DateTime.Now;
        var f = new Factory { Name = "Nhà máy Bắc Ninh" };
        var nvr = new Nvr { Name = "Đầu ghi 01", Host = "192.168.1.249", Factory = f };
        var downs = new List<DownAlert>
        {
            new(new Incident { StartedAt = now.AddMinutes(-12) }, new Camera { Name = "Cổng chính", IpAddress = "192.168.1.101" }, nvr, true),
            new(new Incident { StartedAt = now.AddDays(-1) }, new Camera { Name = "Kho nguyên liệu", IpAddress = "192.168.1.107" }, nvr, false)
        };
        return Build(t, downs, new List<Nvr>(), now, publicUrl ?? "http://localhost");
    }
}
