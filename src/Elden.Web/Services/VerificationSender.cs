using Elden.Web.Models;

namespace Elden.Web.Services;

/// <summary>
/// Doğrulama kodunu hedefe ulaştırır. Hedef "@" içeriyorsa e-posta, değilse SMS.
/// E-posta gerçekten gönderilir (bkz. <see cref="IEmailSender"/>); SMS sağlayıcısı
/// henüz bağlanmadı, o kanal günlüğe yazar.
/// </summary>
public class VerificationSender(IEmailSender email, ILogger<VerificationSender> logger)
{
    public Task SendPasswordResetCodeAsync(
        string destination, string code, CancellationToken cancellationToken = default) =>
        SendAsync(
            destination, code, VerificationPurpose.SifreSifirlama,
            "Şifre sıfırlama kodun",
            "Şifreni sıfırlamak için aşağıdaki kodu gir.",
            cancellationToken);

    public Task SendEmailConfirmationCodeAsync(
        string destination, string code, CancellationToken cancellationToken = default) =>
        SendAsync(
            destination, code, VerificationPurpose.EpostaDogrulama,
            "E-postanı doğrula",
            "Pazarla'ya hoş geldin! Hesabını açmak için aşağıdaki kodu gir.",
            cancellationToken);

    public Task SendTwoFactorCodeAsync(
        string destination, string code, CancellationToken cancellationToken = default) =>
        SendAsync(
            destination, code, VerificationPurpose.IkiAdimliGiris,
            "Giriş doğrulama kodun",
            "Girişini tamamlamak için aşağıdaki kodu gir. Bu girişi sen yapmadıysan şifreni değiştir.",
            cancellationToken);

    private async Task SendAsync(
        string destination,
        string code,
        VerificationPurpose purpose,
        string subject,
        string intro,
        CancellationToken cancellationToken)
    {
        if (!destination.Contains('@', StringComparison.Ordinal))
        {
            // SMS sağlayıcısı bağlanmadı; kod üretildi ama gönderilemiyor.
            logger.LogWarning("[GELİŞTİRME] {Purpose} kodu (SMS) → {Destination}: {Code}",
                purpose, destination, code);

            return;
        }

        await email.SendAsync(destination, $"{subject} · Pazarla", Body(intro, code), cancellationToken);
    }

    /// <summary>
    /// Düz, tek sütunlu HTML. E-posta istemcileri modern CSS'i desteklemiyor; tasarım
    /// sisteminin token'ları burada geçmez, renkler bilerek satır içi ve sabittir.
    /// </summary>
    private static string Body(string intro, string code) =>
        $"""
        <div style="font-family:-apple-system,Segoe UI,Roboto,Helvetica,Arial,sans-serif;max-width:480px;margin:0 auto;padding:24px;color:#1c1c1e">
          <p style="font-size:18px;font-weight:500;margin:0 0 16px">Pazarla</p>
          <p style="font-size:15px;line-height:1.6;margin:0 0 24px">{intro}</p>
          <p style="font-size:32px;font-weight:500;letter-spacing:8px;margin:0 0 24px">{code}</p>
          <p style="font-size:13px;line-height:1.6;color:#6b6b70;margin:0">
            Kod {VerificationCode.Lifetime.TotalMinutes:0} dakika geçerli.
            Bu isteği sen yapmadıysan bu e-postayı yok sayabilirsin.
          </p>
        </div>
        """;
}
