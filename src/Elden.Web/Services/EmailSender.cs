using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Elden.Web.Services;

public class EmailOptions
{
    public const string Section = "Email";

    public string Host { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;

    /// <summary>Gönderen adres — alıcının "kimden" satırında gördüğü.</summary>
    public string From { get; set; } = "";

    public string DisplayName { get; set; } = "Pazarla";

    /// <summary>SMTP kullanıcı adı; boş bırakılırsa <see cref="From"/> kullanılır.</summary>
    public string User { get; set; } = "";

    /// <summary>
    /// SMTP şifresi (Gmail'de uygulama şifresi). <b>appsettings.json'a yazılmaz</b> —
    /// user-secrets ya da ortam değişkeninden gelir. Boşsa e-posta gönderilmez,
    /// kodlar yalnızca günlüğe yazılır (bkz. <see cref="LoggingEmailSender"/>).
    /// </summary>
    public string Password { get; set; } = "";

    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>
    /// SMTP'ye verilecek kullanıcı adı. <see cref="User"/> ayrı verilmediyse gönderen
    /// adresin kendisi kullanılır — Gmail'de ikisi zaten aynı hesaptır.
    /// </summary>
    public string SenderAddress => string.IsNullOrWhiteSpace(User) ? From : User;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host)
        && !string.IsNullOrWhiteSpace(From)
        && !string.IsNullOrWhiteSpace(Password);
}

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default);
}

/// <summary>
/// SMTP üzerinden gerçek gönderim. MailKit kullanılır: <c>System.Net.Mail.SmtpClient</c>
/// Gmail'e STARTTLS ile kimlik doğrulayamıyor, AUTH'u hiç denemeden 5.7.0 dönüyor.
/// </summary>
public class SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private readonly EmailOptions _options = options.Value;

    /// <summary>
    /// Gönderim başarısız olursa <b>fırlatmaz</b>: kod veritabanında zaten üretildi, akış
    /// devam edebilmeli. Kullanıcı kodu alamazsa "yeniden gönder" ile tekrar dener; sebep
    /// günlüğe düşer.
    /// </summary>
    public async Task SendAsync(
        string to, string subject, string body, CancellationToken cancellationToken = default)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.DisplayName, _options.From));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = subject;
        message.Body = new TextPart("html") { Text = body };

        using var client = new SmtpClient { Timeout = _options.TimeoutSeconds * 1000 };

        try
        {
            await client.ConnectAsync(_options.Host, _options.Port, SecureSocketOptions.StartTls, cancellationToken);
            await client.AuthenticateAsync(_options.SenderAddress, _options.Password, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
        }
        catch (Exception exception)
        {
            // Gönderilemeyen kod kullanıcıyı akışın ortasında bırakır; sebebi günlüğe düşsün.
            // Çağıran taraf yine de akışa devam eder — kodun varlığı e-postaya bağlı değil.
            logger.LogError(exception, "E-posta gönderilemedi: {Subject} → {To}", subject, to);
        }
    }
}

/// <summary>
/// SMTP yapılandırılmamışken devreye girer: e-posta göndermez, gövdeyi günlüğe yazar.
/// Geliştirici gizli anahtar kurmadan da kayıt/giriş akışlarını uçtan uca deneyebilsin.
/// </summary>
public class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(
        string to, string subject, string body, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("[GELİŞTİRME] E-posta gönderilmedi → {To} · {Subject}\n{Body}", to, subject, body);

        return Task.CompletedTask;
    }
}
