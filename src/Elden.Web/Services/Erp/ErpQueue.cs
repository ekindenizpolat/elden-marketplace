using Elden.Web.Data;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services.Erp;

/// <summary>Bir gönderim turunun sonucu.</summary>
public record ErpDispatchResult(int Attempted, int Sent)
{
    public static readonly ErpDispatchResult Empty = new(0, 0);

    /// <summary>Denenip gönderilemeyenler — kuyrukta kalırlar, bir sonraki turda tekrar denenir.</summary>
    public int Failed => Attempted - Sent;
}

/// <summary>
/// ERP'ye ulaşmamış faturaların kuyruğu. Bekleyen kuyruk, ödemesi alınmış ama
/// <c>ErpSentAt</c>'i boş kalmış siparişlerdir: satın alma anındaki gönderim "en iyi
/// çaba"dır, ERP o an erişilemezse ödeme geri alınmaz, paket siparişte bekler.
///
/// Gönderim mantığı arka plan işinden ayrı duruyor çünkü iki çağıranı var: 15 dakikada bir
/// çalışan <see cref="ErpDispatchService"/> ve yönetim panelindeki "kuyruğu şimdi işle"
/// düğmesi. Uç bağlanmadan önce akışın denenebilmesi elle tetiklemeye bağlı.
/// </summary>
public class ErpQueue(
    EldenDbContext db,
    IErpClient client,
    ErpInvoiceBuilder builder,
    ErpAccountResolver accounts,
    ILogger<ErpQueue> logger)
{
    /// <summary>Bir turda en fazla kaç fatura denenir — ERP'yi bir anda boğmamak için.</summary>
    public const int BatchSize = 20;

    /// <summary>Gönderilmeyi bekleyen fatura sayısı.</summary>
    public Task<int> PendingCountAsync(CancellationToken cancellationToken = default) =>
        Pending().CountAsync(cancellationToken);

    /// <param name="onlyOrderId">
    /// Verilirse yalnızca o sipariş denenir — panelden tek fatura tekrar gönderilebilsin.
    /// </param>
    public async Task<ErpDispatchResult> DispatchAsync(
        Guid? onlyOrderId = null, CancellationToken cancellationToken = default)
    {
        var query = Pending();

        if (onlyOrderId is { } id)
        {
            query = query.Where(order => order.Id == id);
        }

        // En eskisinden başlanır: kuyrukta en uzun bekleyen fatura önce çıksın.
        var pending = await query
            .Include(order => order.Lines)
            .OrderBy(order => order.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return ErpDispatchResult.Empty;
        }

        var sent = 0;

        foreach (var order in pending)
        {
            // Önce cari: kart açılmadan gönderilen fatura, ERP'de karşılığı olmayan bir
            // hesap koduna düşer. Açılamıyorsa bu tur atlanır, sipariş kuyrukta kalır.
            //
            // Çözümleme (bulunamazsa üretme) burada da yapılır: cari kaydı gelmeden önce
            // oluşmuş siparişlerin hesap kodu boştur, kuyrukta sonsuza kadar kalmasınlar.
            var account = await accounts.ResolveAsync(order, cancellationToken);

            order.ErpAccountCode ??= account.AccountCode;

            if (!await accounts.EnsureSentAsync(account, order, cancellationToken))
            {
                continue;
            }

            // Paket siparişten yeniden kurulur: saklanan JSON kaydın kendisi, kaynak değil.
            // Böylece eşleme kuralı değişirse bekleyen faturalar yeni kuralla gider.
            if (await client.SendInvoiceAsync(builder.Build(order), cancellationToken))
            {
                order.ErpSentAt = DateTime.UtcNow;
                sent++;
            }
        }

        // Kart gönderimleri de işaretlendiği için kayıt her turda yazılır.
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "ERP kuyruğu: {Pending} bekleyen fatura denendi, {Sent} tanesi gönderildi.",
            pending.Count, sent);

        return new ErpDispatchResult(pending.Count, sent);
    }

    private IQueryable<Order> Pending() =>
        db.Orders.Where(order => order.Status == OrderStatus.Odendi
                                 && order.ErpPayloadJson != null
                                 && order.ErpSentAt == null);
}
