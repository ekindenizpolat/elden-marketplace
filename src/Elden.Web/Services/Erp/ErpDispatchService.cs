namespace Elden.Web.Services.Erp;

/// <summary>
/// ERP'ye ulaşmamış faturaları düzenli aralıkla yeniden gönderir. İşin kendisi
/// <see cref="ErpQueue"/> içinde; burada yalnızca zamanlama var — aynı kuyruk yönetim
/// panelinden elle de işletilebiliyor.
///
/// Bu servis olmadan bekleyen kuyruğu kimse boşaltmaz ve faturalar sessizce birikir.
/// Hangfire kurulunca oraya taşınır; o zamana kadar barındırılan servis yeter
/// (<see cref="ListingExpiryService"/> ile aynı desen).
/// </summary>
public class ErpDispatchService(IServiceScopeFactory scopes, ILogger<ErpDispatchService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();

                    await scope.ServiceProvider
                        .GetRequiredService<ErpQueue>()
                        .DispatchAsync(cancellationToken: stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Arka plan işi uygulamayı düşürmez; bir sonraki turda tekrar denenir.
                    logger.LogError(exception, "Bekleyen ERP faturaları gönderilemedi.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Uygulama kapanırken zamanlayıcının iptal edilmesi normaldir. İstisna dışarı
            // taşarsa Visual Studio bunu kullanıcı tarafından işlenmeyen hata gibi durdurur.
        }
    }
}
