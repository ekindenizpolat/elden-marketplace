using Elden.Web.Data;
using Elden.Web.Services;
using Elden.Web.Services.Erp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Elden.Web.Tests.Services;

/// <summary>
/// Testlerin ihtiyaç duyduğu servis kurulumu tek yerde. <see cref="CheckoutService"/>
/// çoğu testte yalnızca yayın kotası için gerekiyor; sahte ödeme ve günlükleyen ERP ile
/// kurulur — para hareketi ya da dış çağrı olmaz.
/// </summary>
public static class TestServices
{
    public static NotificationService Notifications(EldenDbContext db) =>
        new(db, NullLogger<NotificationService>.Instance);

    public static CheckoutService Checkout(EldenDbContext db)
    {
        var options = Options.Create(new ErpOptions());
        var invoices = new ErpInvoiceBuilder(options);
        var client = new LoggingErpClient(invoices, options, NullLogger<LoggingErpClient>.Instance);

        return new CheckoutService(
            db,
            new FakePaymentGateway(NullLogger<FakePaymentGateway>.Instance),
            client,
            invoices,
            new ErpAccountResolver(db, client, invoices, options, NullLogger<ErpAccountResolver>.Instance),
            Notifications(db),
            Options.Create(new CommerceOptions()),
            NullLogger<CheckoutService>.Instance);
    }
}
