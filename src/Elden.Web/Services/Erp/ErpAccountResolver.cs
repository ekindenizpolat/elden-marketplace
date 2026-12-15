using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services.Erp;

/// <summary>
/// Faturanın kesileceği cari kartı bulur ya da açar.
///
/// Akış: önce bizdeki eşleme tablosuna, sonra ERP'ye sorulur; ikisinde de yoksa yeni bir
/// kod üretilip kart açılır. Kodu ERP değil biz ürettiğimiz için mükerrer kart açmamak da
/// bizim sorumluluğumuz — numara benzersiz indeksle korunur.
///
/// Kart açma isteği ERP'ye ulaşmasa bile kod üretilir ve kayıt bizde açılır: sipariş
/// beklemesin, fatura paketi kesintisiz hazırlansın. Gönderilmemiş kart
/// <see cref="ErpAccount.SentAt"/> boş kalır, kuyruk onu faturadan önce tamamlar.
/// </summary>
public class ErpAccountResolver(
    EldenDbContext db,
    IErpClient client,
    ErpInvoiceBuilder builder,
    IOptions<ErpOptions> options,
    ILogger<ErpAccountResolver> logger)
{
    private readonly ErpOptions _options = options.Value;

    /// <summary>
    /// Sipariş için cari kaydını döner; yoksa açar ve <b>hemen kaydeder</b>. Kart siparişin
    /// işleminin içinde yazılmaz: aynı numaraya ikinci kart denemesi, ödemesi çoktan alınmış
    /// bir siparişi geri sardırırdı. Kart siparişten bağımsız bir varlıktır.
    ///
    /// Kart gönderimi bu adımda denenmez — satın alma akışı dış sistemin hızına bağlanmasın.
    /// </summary>
    public async Task<ErpAccount> ResolveAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(order, cancellationToken) is { } existing)
        {
            return existing;
        }

        // ERP'de elle açılmış bir kart olabilir (test carisi gibi). Uç bağlı değilken
        // dönen "bulunamadı" gerçek bir cevap sayılmaz; o durumda sorgu atlanır.
        var known = client.IsAvailable
            ? await FindInErpAsync(order.TaxNumber, cancellationToken)
            : null;

        var account = new ErpAccount
        {
            Id = SequentialGuid.Create(),
            TaxNumber = order.TaxNumber,
            AccountCode = known ?? builder.FormatAccountCode(await NextSequenceAsync(cancellationToken)),
            LegalName = order.LegalName,
            CreatedAt = DateTime.UtcNow,
            // ERP'de zaten varsa açılacak bir şey yok; kaydı açılmış sayarız.
            SentAt = known is null ? null : DateTime.UtcNow
        };

        db.ErpAccounts.Add(account);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateKey(exception))
        {
            // Başka bir istek aynı numaraya kartı bizden önce açtı. Kaybeden taraf kendi
            // kaydını bırakır, açılanı kullanır — numara başına tek kart kuralı bozulmaz.
            db.Entry(account).State = EntityState.Detached;

            logger.LogInformation(
                "Cari kartı başka bir istek tarafından açılmış — {TaxNumber}", order.TaxNumber);

            return await db.ErpAccounts.FirstAsync(a => a.TaxNumber == order.TaxNumber, cancellationToken);
        }

        return account;
    }

    /// <summary>
    /// Kartın ERP'de açıldığından emin olur. Zaten açıksa hiçbir şey yapmaz; açılamazsa
    /// <c>false</c> döner ve fatura gönderilmez — sırası bozulmuş fatura ERP'de karşılıksız
    /// bir hesap koduna düşerdi.
    /// </summary>
    public async Task<bool> EnsureSentAsync(
        ErpAccount account, Order order, CancellationToken cancellationToken = default)
    {
        if (account.SentAt is not null)
        {
            return true;
        }

        if (!await client.CreateAccountAsync(
                builder.BuildAccount(order, account.AccountCode), cancellationToken))
        {
            return false;
        }

        account.SentAt = DateTime.UtcNow;

        return true;
    }

    /// <summary>
    /// Siparişin cari kaydı. Önce izlenen (henüz kaydedilmemiş) kayıtlara bakılır: aynı
    /// bağlamda arka arkaya işlenen iki sipariş aynı numaraya ikinci kart açmasın.
    /// </summary>
    public async Task<ErpAccount?> FindAsync(Order order, CancellationToken cancellationToken = default) =>
        db.ErpAccounts.Local.FirstOrDefault(a => a.TaxNumber == order.TaxNumber)
        ?? await db.ErpAccounts.FirstOrDefaultAsync(a => a.TaxNumber == order.TaxNumber, cancellationToken);

    /// <summary>Benzersiz indeks ihlali (2601/2627) — yarışı kaybettiğimiz durum.</summary>
    private static bool IsDuplicateKey(DbUpdateException exception) =>
        exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };

    private async Task<string?> FindInErpAsync(string taxNumber, CancellationToken cancellationToken)
    {
        try
        {
            return await client.FindAccountAsync(taxNumber, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Sorgu başarısızsa yeni kod üretilir. Kart ERP'de gerçekten varsa açma isteği
            // reddedilir ve kuyruk aynı kaydı yeniden dener; para akışı etkilenmez.
            logger.LogWarning(exception, "ERP cari sorgusu yapılamadı — {TaxNumber}", taxNumber);

            return null;
        }
    }

    /// <summary>
    /// Sıra numarası veritabanı dizisinden alınır: iki eşzamanlı satın alma aynı cari
    /// kodunu üretemesin. <c>NEXT VALUE FOR</c> tek başına atomiktir, kilit gerekmez.
    /// </summary>
    private async Task<int> NextSequenceAsync(CancellationToken cancellationToken)
    {
        var connection = db.Database.GetDbConnection();

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT NEXT VALUE FOR [{EldenDbContext.AccountNumberSequence}]";

        if (db.Database.CurrentTransaction is { } transaction)
        {
            command.Transaction = transaction.GetDbTransaction();
        }

        var opened = connection.State != System.Data.ConnectionState.Open;

        if (opened)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        }
        finally
        {
            if (opened)
            {
                await connection.CloseAsync();
            }
        }
    }
}
