using System.Net;
using System.Net.Sockets;
using System.Xml.Linq;
using CameraMonitor.Models;

namespace CameraMonitor.Services;

/// <summary>Kết quả kiểm tra 1 camera.</summary>
public record CameraProbe(string Key, string Name, string? Ip, bool Online);

public interface INvrClient
{
    /// <summary>true nếu danh sách camera được lấy tự động từ đầu ghi.</summary>
    bool SyncsCamerasFromDevice { get; }

    /// <summary>
    /// Kiểm tra đầu ghi và trả về trạng thái từng camera.
    /// Ném exception nếu KHÔNG kết nối được đầu ghi (khác với camera mất kết nối).
    /// </summary>
    Task<IReadOnlyList<CameraProbe>> ProbeAsync(Nvr nvr, string password, CancellationToken ct);
}

public static class NvrClients
{
    private static readonly TcpProbeClient Tcp = new();
    private static readonly HikvisionIsapiClient Hik = new();

    public static INvrClient For(NvrType type) => type switch
    {
        NvrType.HikvisionIsapi => Hik,
        _ => Tcp
    };
}

/// <summary>
/// Chế độ chung cho mọi hãng: kết nối TCP tới đầu ghi (cổng quản trị),
/// rồi kết nối TCP tới từng camera (mặc định cổng RTSP 554). Camera do admin nhập tay.
/// </summary>
public class TcpProbeClient : INvrClient
{
    public bool SyncsCamerasFromDevice => false;

    public async Task<IReadOnlyList<CameraProbe>> ProbeAsync(Nvr nvr, string password, CancellationToken ct)
    {
        var nvrPort = nvr.Port ?? (nvr.UseHttps ? 443 : 80);
        if (!await TryConnectAsync(nvr.Host, nvrPort, TimeSpan.FromSeconds(5), ct))
            throw new InvalidOperationException($"Không kết nối được tới đầu ghi {nvr.Host}:{nvrPort}");

        var cameras = nvr.Cameras.Where(c => c.IsActive && !string.IsNullOrWhiteSpace(c.IpAddress)).ToList();
        using var gate = new SemaphoreSlim(20);
        var tasks = cameras.Select(async c =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var ok = await TryConnectAsync(c.IpAddress!, c.Port ?? 554, TimeSpan.FromSeconds(3), ct);
                return new CameraProbe(c.Id.ToString(), c.Name, c.IpAddress, ok);
            }
            finally
            {
                gate.Release();
            }
        });
        return await Task.WhenAll(tasks);
    }

    private static async Task<bool> TryConnectAsync(string host, int port, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, cts.Token);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Đầu ghi Hikvision: đọc danh sách kênh IP và trạng thái online/offline qua ISAPI
/// (/ISAPI/ContentMgmt/InputProxy/channels và .../channels/status), xác thực Digest/Basic.
/// LƯU Ý: chưa được kiểm thử với thiết bị thật; cần thử với đầu ghi của bạn.
/// </summary>
public class HikvisionIsapiClient : INvrClient
{
    public bool SyncsCamerasFromDevice => true;

    public async Task<IReadOnlyList<CameraProbe>> ProbeAsync(Nvr nvr, string password, CancellationToken ct)
    {
        var scheme = nvr.UseHttps ? "https" : "http";
        var port = nvr.Port ?? (nvr.UseHttps ? 443 : 80);
        var baseUri = new Uri($"{scheme}://{nvr.Host}:{port}");

        var credentials = new NetworkCredential(nvr.Username ?? "", password);
        var cache = new CredentialCache
        {
            { baseUri, "Digest", credentials },
            { baseUri, "Basic", credentials }
        };

        using var handler = new HttpClientHandler
        {
            Credentials = cache,
            // Đầu ghi trong LAN thường dùng chứng chỉ tự ký.
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        using var http = new HttpClient(handler) { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(15) };

        var channelsXml = await GetXmlAsync(http, "/ISAPI/ContentMgmt/InputProxy/channels", ct);
        var statusXml = await GetXmlAsync(http, "/ISAPI/ContentMgmt/InputProxy/channels/status", ct);

        var online = new Dictionary<string, bool>();
        foreach (var e in statusXml.Descendants().Where(x => x.Name.LocalName == "InputProxyChannelStatus"))
        {
            var id = Child(e, "id");
            if (id is null) continue;
            online[id] = string.Equals(Child(e, "online"), "true", StringComparison.OrdinalIgnoreCase);
        }

        var result = new List<CameraProbe>();
        foreach (var e in channelsXml.Descendants().Where(x => x.Name.LocalName == "InputProxyChannel"))
        {
            var id = Child(e, "id");
            if (id is null) continue;
            var name = Child(e, "name");
            var ip = Child(e, "ipAddress");
            result.Add(new CameraProbe(
                id,
                string.IsNullOrWhiteSpace(name) ? $"Kênh {id}" : name!,
                ip,
                online.TryGetValue(id, out var o) && o));
        }
        return result;
    }

    private static async Task<XDocument> GetXmlAsync(HttpClient http, string path, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await http.GetAsync(path, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException($"Hết thời gian chờ khi gọi {http.BaseAddress} (15 giây). Kiểm tra IP, cổng, VPN/tường lửa, hoặc thử bật/tắt HTTPS.");
        }
        catch (Exception ex)
        {
            var root = ex;
            while (root.InnerException is not null) root = root.InnerException;
            throw new InvalidOperationException(
                $"Không kết nối được {http.BaseAddress}: {root.Message}. Kiểm tra IP, cổng, HTTPS bật/tắt cho đúng với đầu ghi.");
        }

        using (resp)
        {
            var body = await resp.Content.ReadAsStringAsync(ct);
            switch (resp.StatusCode)
            {
                case HttpStatusCode.Unauthorized:
                    throw new InvalidOperationException(
                        "Đầu ghi từ chối đăng nhập (401): sai tài khoản/mật khẩu, hoặc tài khoản đang bị khoá tạm do nhập sai nhiều lần (đợi ~30 phút hoặc mở khoá trên đầu ghi).");
                case HttpStatusCode.Forbidden:
                    throw new InvalidOperationException(
                        $"Tài khoản không đủ quyền (403) khi gọi {path}. Cho tài khoản quyền xem từ xa / cấu hình trên đầu ghi.");
                case HttpStatusCode.NotFound:
                case HttpStatusCode.NotImplemented:
                    throw new InvalidOperationException(
                        $"Đầu ghi không có {path} ({(int)resp.StatusCode}). Thường gặp khi thiết bị là đầu ghi analog/DVR (không có kênh IP) hoặc không hỗ trợ ISAPI; hãy dùng chế độ Kiểm tra TCP.");
            }
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Đầu ghi trả lỗi {(int)resp.StatusCode} khi gọi {path}: {Snip(body)}");
            try
            {
                return XDocument.Parse(body);
            }
            catch (Exception)
            {
                throw new InvalidOperationException(
                    $"Phản hồi từ {path} không phải XML ISAPI (có thể IP/cổng trỏ nhầm sang trang khác): {Snip(body)}");
            }
        }
    }

    private static string Snip(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > 200 ? s[..200] + "…" : s;
    }

    private static string? Child(XElement parent, string localName) =>
        parent.Descendants().FirstOrDefault(x => x.Name.LocalName == localName)?.Value?.Trim();
}
