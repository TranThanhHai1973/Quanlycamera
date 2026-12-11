using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Services;

public class SecurityOptions
{
    public bool LanOnly { get; set; } = true;
    public List<string> AllowedNetworks { get; set; } = new();
}

/// <summary>Băm mật khẩu bằng PBKDF2-SHA256 (có muối, nhiều vòng lặp).</summary>
public class PasswordService
{
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string stored)
    {
        try
        {
            var parts = stored.Split('.');
            if (parts.Length != 4 || parts[0] != "v1") return false;
            var iterations = int.Parse(parts[1]);
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>Mã hoá mật khẩu đầu ghi lưu trong CSDL (khoá nằm ở thư mục App_Data/keys).</summary>
public class SecretProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("CameraMonitor.NvrPassword.v1");

    public string Protect(string plain) => _protector.Protect(plain);

    public string Unprotect(string? protectedText)
    {
        if (string.IsNullOrEmpty(protectedText)) return "";
        return _protector.Unprotect(protectedText);
    }
}

/// <summary>Chặn thử mật khẩu liên tục: sai 5 lần thì khoá 5 phút (theo IP + tên đăng nhập).</summary>
public class LoginThrottle
{
    private record Entry(int Count, DateTime? LockedUntil);
    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(5);

    private static string Key(string ip, string user) => $"{ip}|{user.ToLowerInvariant()}";

    public TimeSpan? RemainingLock(string ip, string user)
    {
        if (_entries.TryGetValue(Key(ip, user), out var e) && e.LockedUntil is { } until && until > DateTime.Now)
            return until - DateTime.Now;
        return null;
    }

    public void Fail(string ip, string user)
    {
        _entries.AddOrUpdate(Key(ip, user),
            _ => new Entry(1, null),
            (_, old) =>
            {
                var count = old.LockedUntil is { } u && u <= DateTime.Now ? 1 : old.Count + 1;
                return count >= MaxFailures ? new Entry(0, DateTime.Now + LockTime) : new Entry(count, null);
            });
    }

    public void Success(string ip, string user) => _entries.TryRemove(Key(ip, user), out _);
}

/// <summary>Chỉ cho phép truy cập từ các dải mạng nội bộ (LAN/VPN) khai báo trong appsettings.</summary>
public class LanOnlyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly bool _enabled;
    private readonly List<IPNetwork> _networks = new();
    private readonly ILogger<LanOnlyMiddleware> _log;

    public LanOnlyMiddleware(RequestDelegate next, IOptions<SecurityOptions> options, ILogger<LanOnlyMiddleware> log)
    {
        _next = next;
        _log = log;
        _enabled = options.Value.LanOnly;
        foreach (var cidr in options.Value.AllowedNetworks)
        {
            if (IPNetwork.TryParse(cidr, out var net)) _networks.Add(net);
            else log.LogWarning("Dải mạng không hợp lệ trong Security:AllowedNetworks: {Cidr}", cidr);
        }
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (_enabled)
        {
            var ip = ctx.Connection.RemoteIpAddress;
            if (ip is null || !IsAllowed(ip))
            {
                _log.LogWarning("Chặn truy cập từ ngoài mạng nội bộ: {Ip}", ip);
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                await ctx.Response.WriteAsync("Chỉ được truy cập trong mạng nội bộ.");
                return;
            }
        }
        await _next(ctx);
    }

    private bool IsAllowed(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        foreach (var n in _networks)
            if (n.Contains(ip)) return true;
        return false;
    }
}
