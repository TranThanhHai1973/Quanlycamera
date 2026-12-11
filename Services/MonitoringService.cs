using CameraMonitor.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CameraMonitor.Services;

/// <summary>Dịch vụ nền: chạy vòng giám sát/đồng bộ đầu ghi định kỳ. Chu kỳ lấy từ trang quản trị (mặc định 5 phút).</summary>
public class MonitoringService(
    IServiceScopeFactory scopes,
    IOptions<MonitoringOptions> options,
    ILogger<MonitoringService> log) : BackgroundService
{
    /// <summary>Chu kỳ hiện hành (phút): ưu tiên cấu hình trên web, sau đó appsettings.json.</summary>
    private async Task<int> GetIntervalAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var m = await db.MonitorSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == 1, ct);
            return Math.Max(1, m?.IntervalMinutes ?? options.Value.IntervalMinutes);
        }
        catch (OperationCanceledException) { throw; }
        catch { return Math.Max(1, options.Value.IntervalMinutes); }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, options.Value.StartupDelaySeconds)), stop);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        log.LogInformation("Bắt đầu giám sát camera.");

        while (!stop.IsCancellationRequested)
        {
            var started = DateTime.UtcNow;
            try
            {
                using var scope = scopes.CreateScope();
                var engine = scope.ServiceProvider.GetRequiredService<MonitorEngine>();
                await engine.RunOnceAsync(stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Vòng giám sát gặp lỗi, sẽ thử lại ở chu kỳ sau.");
            }

            // Chờ tới lần chạy kế tiếp; đọc lại chu kỳ mỗi 10 giây để đổi trên web có hiệu lực nhanh.
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    var interval = await GetIntervalAsync(stop);
                    if (DateTime.UtcNow >= started + TimeSpan.FromMinutes(interval)) break;
                    await Task.Delay(TimeSpan.FromSeconds(10), stop);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
