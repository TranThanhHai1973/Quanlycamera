using System.Net;
using System.Text;
using CameraMonitor.Data;
using CameraMonitor.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Services;

public class MonitoringOptions
{
    public int IntervalMinutes { get; set; } = 5;
    public int ConfirmFailures { get; set; } = 2;
    public bool RemindDaily { get; set; } = true;
    public int StartupDelaySeconds { get; set; } = 15;
    public string? PublicUrl { get; set; }
}

/// <summary>Quy tắc gửi thư: tối đa bao nhiêu thư cho mỗi lần mất (0 = không giới hạn) và cách nhau mấy ngày.</summary>
public record AlertPolicy(int MaxMails, int IntervalDays, TimeSpan[]? Slots = null, bool NotifyImmediately = true)
{
    /// <summary>Nếu quá khung giờ này lâu hơn mức dưới đây (vd. máy chủ tắt) thì bỏ qua, không gửi trễ.</summary>
    private static readonly TimeSpan SlotGrace = TimeSpan.FromMinutes(90);

    public bool UseSlots => Slots is { Length: > 0 };

    /// <summary>"08:00,16:30" -> các mốc giờ đã sắp xếp, bỏ trùng/sai.</summary>
    public static TimeSpan[] ParseSlots(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => TimeSpan.TryParseExact(s, @"hh\:mm", null, out var t) ? (TimeSpan?)t : null)
            .Where(t => t.HasValue).Select(t => t!.Value).Distinct().OrderBy(t => t).ToArray();
    }

    /// <summary>
    /// Không dùng khung giờ: thư đầu gửi ngay khi xác nhận mất; các thư sau gửi khi đủ số ngày (ngày lịch) và chưa quá số thư tối đa.
    /// Dùng khung giờ: tới mỗi khung giờ, nếu sự cố đã bắt đầu trước giờ đó (tức là lúc đó camera vẫn mất) và chưa gửi thư nào
    /// từ giờ đó trở đi thì gửi. Có thể gửi thêm một thư ngay lúc phát hiện.
    /// </summary>
    public bool ShouldSend(int sentCount, DateTime? lastSentAt, DateTime startedAt, DateTime now)
    {
        if (!UseSlots)
        {
            if (lastSentAt is null) return true;
            var sent = Math.Max(1, sentCount);               // dữ liệu cũ có LastNotifiedAt nhưng chưa đếm
            if (MaxMails > 0 && sent >= MaxMails) return false;
            return (now.Date - lastSentAt.Value.Date).Days >= Math.Max(1, IntervalDays);
        }

        if (lastSentAt is null && NotifyImmediately) return true;

        // Mốc giờ gần nhất đã qua (hôm nay hoặc hôm qua, để khung giờ sát nửa đêm vẫn đúng).
        DateTime? slot = null;
        foreach (var day in new[] { now.Date.AddDays(-1), now.Date })
            foreach (var s in Slots!)
            {
                var at = day + s;
                if (at <= now && (slot is null || at > slot)) slot = at;
            }
        if (slot is null || now - slot.Value > SlotGrace) return false;
        if (startedAt > slot.Value) return false;                    // lúc đó camera chưa mất
        return lastSentAt is null || lastSentAt.Value < slot.Value;  // chưa gửi thư nào từ mốc này
    }
}

/// <summary>
/// Một vòng giám sát:
///  - kiểm tra từng đầu ghi (song song), rồi từng camera;
///  - camera lỗi liên tiếp N lần (mặc định 2 lần, cách nhau 5 phút) mới coi là MẤT và mở sự cố;
///  - mở sự cố mới thì gửi mail; sự cố kéo dài sang ngày mới thì nhắc 1 mail/ngày;
///  - camera có tín hiệu lại thì đóng sự cố; mất lại sau đó là sự cố mới (gửi mail lại);
///  - đầu ghi không truy cập được thì camera là "không xác định" và chỉ gửi 1 mail cho đầu ghi.
/// Ngày được tính theo giờ của máy chủ.
/// </summary>
public class MonitorEngine(
    AppDbContext db,
    MailService mail,
    SecretProtector protector,
    IOptions<MonitoringOptions> options,
    ILogger<MonitorEngine> log)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private record NvrResult(Nvr Nvr, IReadOnlyList<CameraProbe>? Probes, string? Error);

    /// <summary>Chạy một vòng giám sát. Trả về false nếu vòng khác đang chạy.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        if (!await Gate.WaitAsync(0, ct)) return false;
        try
        {
            await RunCoreAsync(ct);
            return true;
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task RunCoreAsync(CancellationToken ct)
    {
        var opt = options.Value;
        var ms = await db.MonitorSettings.AsNoTracking().FirstOrDefaultAsync(m => m.Id == 1, ct);
        var confirm = Math.Max(1, ms?.ConfirmFailures ?? opt.ConfirmFailures);
        var now = DateTime.Now;

        // Quy tắc gửi thư: ưu tiên cấu hình trên web; chưa có thì suy ra từ appsettings (RemindDaily).
        var setting = await db.AlertSettings.AsNoTracking().FirstOrDefaultAsync(a => a.Id == 1, ct);
        var policy = setting is not null
            ? new AlertPolicy(setting.MaxMailsPerIncident, setting.ResendIntervalDays,
                AlertPolicy.ParseSlots(setting.SendTimes), setting.NotifyImmediately)
            : new AlertPolicy(opt.RemindDaily ? 0 : 1, 1);

        var nvrs = await db.Nvrs
            .Include(n => n.Factory)
            .Include(n => n.Cameras)
            .Where(n => n.MonitoringEnabled && n.Factory.IsActive)
            .ToListAsync(ct);
        if (nvrs.Count == 0) return;

        // 1) Gọi mạng song song (không đụng DbContext trong bước này).
        var results = await Task.WhenAll(nvrs.Select(n => ProbeNvrAsync(n, ct)));

        // 2) Áp dụng kết quả tuần tự.
        var open = (await db.Incidents.Where(i => i.ResolvedAt == null).ToListAsync(ct))
            .GroupBy(i => i.CameraId)
            .ToDictionary(g => g.Key, g => g.First());

        var downAlerts = new List<DownAlert>();
        var nvrAlerts = new List<Nvr>();

        foreach (var r in results)
        {
            var nvr = r.Nvr;
            nvr.LastCheckedAt = now;

            if (r.Probes is null)
            {
                nvr.FailCount++;
                nvr.LastError = Truncate(r.Error, 500);
                if (nvr.FailCount >= confirm)
                {
                    if (nvr.Status != NvrStatus.Down) nvr.LastStatusChangeAt = now;
                    nvr.Status = NvrStatus.Down;
                    foreach (var c in nvr.Cameras.Where(c => c.IsActive))
                    {
                        if (c.Status != CameraStatus.Unknown) c.LastStatusChangeAt = now;
                        c.Status = CameraStatus.Unknown;
                        c.FailCount = 0;
                    }
                    if (policy.ShouldSend(nvr.NotifyCount, nvr.LastNotifiedAt, nvr.LastStatusChangeAt ?? now, now))
                        nvrAlerts.Add(nvr);
                }
                continue;
            }

            if (nvr.Status != NvrStatus.Up) nvr.LastStatusChangeAt = now;
            nvr.Status = NvrStatus.Up;
            nvr.FailCount = 0;
            nvr.LastError = null;
            nvr.LastNotifiedAt = null; // lần mất kế tiếp tính là lần đầu
            nvr.NotifyCount = 0;

            var client = NvrClients.For(nvr.Type);
            if (client.SyncsCamerasFromDevice)
            {
                UpsertCameras(nvr, r.Probes);
                await db.SaveChangesAsync(ct); // để camera mới có Id
            }

            var map = client.SyncsCamerasFromDevice
                ? nvr.Cameras.Where(c => c.ChannelKey != null).GroupBy(c => c.ChannelKey!).ToDictionary(g => g.Key, g => g.First())
                : nvr.Cameras.ToDictionary(c => c.Id.ToString());

            foreach (var probe in r.Probes)
            {
                if (!map.TryGetValue(probe.Key, out var cam) || !cam.IsActive) continue;
                ApplyCamera(cam, nvr, probe.Online, now, confirm, policy, open, downAlerts);
            }

            // Camera bị tắt/xoá khỏi đầu ghi: đóng sự cố đang mở.
            foreach (var cam in nvr.Cameras.Where(c => !c.IsActive))
                if (open.Remove(cam.Id, out var inc)) inc.ResolvedAt = now;
        }

        await db.SaveChangesAsync(ct);

        // 3) Gửi 1 mail tổng hợp cho cả vòng.
        if (downAlerts.Count == 0 && nvrAlerts.Count == 0) return;

        var recipients = await db.AlertRecipients.Where(x => x.IsActive).Select(x => x.Email).ToListAsync(ct);
        if (recipients.Count == 0)
        {
            log.LogWarning("Có cảnh báo nhưng chưa có email nhận nào được khai báo; sẽ gửi khi có người nhận.");
            return;
        }

        var texts = MailTexts.From(await db.MailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == 1, ct));
        var (subject, html) = MailComposer.Build(texts, downAlerts, nvrAlerts, now, opt.PublicUrl);
        var (ok, error) = await mail.SendAsync(recipients, subject, html, ct);

        db.NotificationLogs.Add(new NotificationLog
        {
            SentAt = now,
            Kind = "Cảnh báo",
            Subject = Truncate(subject, 300)!,
            Recipients = Truncate(string.Join(", ", recipients), 2000)!,
            Success = ok,
            Error = Truncate(error, 1000)
        });

        if (ok)
        {
            foreach (var a in downAlerts) { a.Incident.LastNotifiedAt = now; a.Incident.NotifyCount++; }
            foreach (var n in nvrAlerts) { n.LastNotifiedAt = now; n.NotifyCount++; }
        }
        else
        {
            log.LogError("Gửi mail cảnh báo thất bại, sẽ thử lại ở vòng sau: {Error}", error);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<NvrResult> ProbeNvrAsync(Nvr nvr, CancellationToken ct)
    {
        try
        {
            var password = protector.Unprotect(nvr.PasswordProtected);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(60));
            var probes = await NvrClients.For(nvr.Type).ProbeAsync(nvr, password, cts.Token);
            return new NvrResult(nvr, probes, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            log.LogWarning("Đầu ghi {Nvr} ({Host}) lỗi: {Message}", nvr.Name, nvr.Host, ex.Message);
            return new NvrResult(nvr, null, ex.Message);
        }
    }

    private void ApplyCamera(
        Camera cam, Nvr nvr, bool online, DateTime now, int confirm, AlertPolicy policy,
        Dictionary<int, Incident> open, List<DownAlert> alerts)
    {
        cam.LastCheckedAt = now;

        if (online)
        {
            if (open.Remove(cam.Id, out var incident)) incident.ResolvedAt = now;
            if (cam.Status != CameraStatus.Up) cam.LastStatusChangeAt = now;
            cam.Status = CameraStatus.Up;
            cam.FailCount = 0;
            cam.FirstFailAt = null;
            return;
        }

        cam.FailCount++;
        cam.FirstFailAt ??= now;

        if (cam.FailCount < confirm)
        {
            if (cam.Status != CameraStatus.Down)
            {
                if (cam.Status != CameraStatus.Suspect) cam.LastStatusChangeAt = now;
                cam.Status = CameraStatus.Suspect;
            }
            return;
        }

        if (cam.Status != CameraStatus.Down) cam.LastStatusChangeAt = cam.FirstFailAt ?? now;
        cam.Status = CameraStatus.Down;

        if (!open.TryGetValue(cam.Id, out var current))
        {
            current = new Incident { CameraId = cam.Id, StartedAt = cam.FirstFailAt ?? now };
            db.Incidents.Add(current);
            open[cam.Id] = current;
            if (policy.ShouldSend(0, null, current.StartedAt, now))
                alerts.Add(new DownAlert(current, cam, nvr, true));
        }
        else if (policy.ShouldSend(current.NotifyCount, current.LastNotifiedAt, current.StartedAt, now))
        {
            alerts.Add(new DownAlert(current, cam, nvr, false));
        }
    }

    private static void UpsertCameras(Nvr nvr, IReadOnlyList<CameraProbe> probes)
    {
        var byKey = nvr.Cameras.Where(c => c.ChannelKey != null)
            .GroupBy(c => c.ChannelKey!).ToDictionary(g => g.Key, g => g.First());
        var seen = new HashSet<string>();

        foreach (var p in probes)
        {
            seen.Add(p.Key);
            if (byKey.TryGetValue(p.Key, out var cam))
            {
                cam.Name = Truncate(p.Name, 200)!;
                cam.IpAddress = p.Ip;
                cam.IsActive = true;
            }
            else
            {
                nvr.Cameras.Add(new Camera
                {
                    NvrId = nvr.Id,
                    ChannelKey = p.Key,
                    Name = Truncate(p.Name, 200)!,
                    IpAddress = p.Ip,
                    IsActive = true,
                    Status = CameraStatus.Unknown
                });
            }
        }

        foreach (var cam in nvr.Cameras.Where(c => c.ChannelKey != null && !seen.Contains(c.ChannelKey!)))
            cam.IsActive = false;
    }

    /// <summary>Kiểm tra thử một đầu ghi (nút "Kiểm tra kết nối" ở trang quản trị).</summary>
    public async Task<(bool Ok, string Message)> TestAsync(int nvrId, CancellationToken ct)
    {
        var nvr = await db.Nvrs.Include(n => n.Cameras).FirstOrDefaultAsync(n => n.Id == nvrId, ct);
        if (nvr is null) return (false, "Không tìm thấy đầu ghi.");
        try
        {
            var password = protector.Unprotect(nvr.PasswordProtected);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(60));
            var probes = await NvrClients.For(nvr.Type).ProbeAsync(nvr, password, cts.Token);
            var online = probes.Count(p => p.Online);
            return (true, $"Kết nối thành công: {probes.Count} camera, {online} đang hoạt động, {probes.Count - online} mất kết nối.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, "Kết nối thất bại: " + ex.Message);
        }
    }

    /// <summary>Đồng bộ danh sách camera từ đầu ghi (chỉ với loại hỗ trợ).</summary>
    public async Task<(bool Ok, string Message)> SyncCamerasAsync(int nvrId, CancellationToken ct)
    {
        var nvr = await db.Nvrs.Include(n => n.Cameras).FirstOrDefaultAsync(n => n.Id == nvrId, ct);
        if (nvr is null) return (false, "Không tìm thấy đầu ghi.");
        var client = NvrClients.For(nvr.Type);
        if (!client.SyncsCamerasFromDevice)
            return (false, "Loại đầu ghi này không đồng bộ tự động. Hãy thêm camera thủ công.");
        try
        {
            var password = protector.Unprotect(nvr.PasswordProtected);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(60));
            var probes = await client.ProbeAsync(nvr, password, cts.Token);
            UpsertCameras(nvr, probes);
            await db.SaveChangesAsync(ct);
            return (true, $"Đã đồng bộ {probes.Count} camera từ đầu ghi.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, "Đồng bộ thất bại: " + ex.Message);
        }
    }

    private static string? Truncate(string? s, int max) =>
        s is null ? null : (s.Length <= max ? s : s[..max]);
}
