using System.Security.Cryptography;
using System.Text;
using Elden.Web.Data;
using Elden.Web.Helpers;
using Elden.Web.Models;
using Elden.Web.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elden.Web.Services;

/// <summary>
/// Hesap işleri (2a, 2b, 2c) ve kullanıcı okumaları. ASP.NET Core Identity'yi doğrudan
/// kullanır; şifre sıfırlama biletleri kendi tablosunda (<see cref="PasswordResetCode"/>) durur.
/// </summary>
public class AccountService(
    EldenDbContext db,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    VerificationSender sender,
    ImageStorage storage)
{
    // — kayıt ve giriş —

    /// <summary>
    /// Yeni hesap açar. Hesap <b>doğrulanmamış</b> başlar ve oturum açılmaz — dönen bilet
    /// e-posta doğrulama ekranına taşınır, oturum kod girildikten sonra açılır.
    /// </summary>
    public async Task<Result<VerificationTicket>> RegisterAsync(
        RegisterViewModel form, CancellationToken cancellationToken = default)
    {
        var user = new ApplicationUser
        {
            Id = SequentialGuid.Create(),
            UserName = form.Email.Trim(),
            Email = form.Email.Trim(),
            PhoneNumber = TurkishPhone.Normalize(form.Phone),
            DisplayName = $"{form.FirstName.Trim()} {form.LastName.Trim()}",
            MarketingOptIn = form.MarketingOptIn,

            // İki adımlı giriş zorunlu — kapatılamıyor, bayrak da hesapla birlikte doğuyor.
            TwoFactorEnabled = true
        };

        var created = await users.CreateAsync(user, form.Password);

        if (!created.Succeeded)
        {
            return Result<VerificationTicket>.Failure(created.Errors.Select(e => e.Description).ToArray());
        }

        // Hesap doğrulanmamış açılır; kod hemen yola çıkar, kullanıcı doğrulama ekranına iner.
        var ticket = await IssueCodeAsync(
            user, VerificationPurpose.EpostaDogrulama, user.Email!, cancellationToken);

        return Result<VerificationTicket>.Success(ticket);
    }

    /// <summary>
    /// E-posta ya da telefonla şifreli giriş. Şifre doğruysa oturum <b>hiçbir zaman</b> o anda
    /// açılmaz: e-posta doğrulanmamışsa doğrulama, doğrulanmışsa iki adımlı giriş kodu gerekir
    /// (bkz. <see cref="SignInStep"/>). İki adımlı giriş zorunludur, hesap ayarıyla kapatılamaz.
    /// </summary>
    public async Task<Result<SignInStep>> SignInAsync(string emailOrPhone, string password)
    {
        const string Invalid = "E-posta veya şifre hatalı.";

        var user = await FindAsync(emailOrPhone.Trim());

        // Kullanıcı bulunamadığında da aynı mesaj döner — hangi e-postanın kayıtlı
        // olduğu denemeyle öğrenilemesin.
        if (user is null)
        {
            return Result<SignInStep>.Failure(Invalid);
        }

        // Şifre burada doğrulanır ama oturum açılmaz: ikinci adım gerekiyorsa oturumu
        // açan taraf o adımın sonudur. Kilitlenme sayacı yine işler.
        var check = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (!check.Succeeded)
        {
            return Result<SignInStep>.Failure(check.IsLockedOut
                ? "Çok fazla denendi, hesap kısa süreliğine kilitli. Birazdan tekrar dene."
                : Invalid);
        }

        if (!user.EmailConfirmed)
        {
            return Result<SignInStep>.Success(SignInStep.EpostaDogrulanmali(user.Email ?? emailOrPhone.Trim()));
        }

        // Kullanıcı ayarına bakılmaz: ikinci adım herkes için zorunlu. Eski hesaplarda
        // bayrak kapalı kalmış olabilir (göç onu da açar) — karar burada verilir.
        return Result<SignInStep>.Success(SignInStep.IkinciAdimGerekli(user.Id));
    }

    public Task SignOutAsync() => signIn.SignOutAsync();

    /// <summary>Kayıt formundaki canlı e-posta kontrolü (2b, 400 ms debounce).</summary>
    public async Task<bool> IsEmailAvailableAsync(string email) =>
        await users.FindByEmailAsync(email.Trim()) is null;

    // — doğrulama kodu üretimi (üç akışın ortak adımı) —

    /// <summary>
    /// Verilen amaç için kod üretir, saklar ve gönderir. Son <see cref="VerificationCode.ResendDelay"/>
    /// içinde aynı amaçla kod istendiyse yenisi üretilmez; var olan bilet döner — geri sayım bunun için.
    /// </summary>
    private async Task<VerificationTicket> IssueCodeAsync(
        ApplicationUser user,
        VerificationPurpose purpose,
        string destination,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var masked = MaskDestination(destination);

        var recent = await db.VerificationCodes
            .Where(c => c.UserId == user.Id
                        && c.Purpose == purpose
                        && c.ConsumedAt == null
                        && c.CreatedAt > now - VerificationCode.ResendDelay)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (recent is not null)
        {
            return new VerificationTicket(recent.Id, masked, recent.CreatedAt + VerificationCode.ResendDelay);
        }

        var code = CreateCode();
        var salt = RandomNumberGenerator.GetBytes(16);

        var entry = new VerificationCode
        {
            UserId = user.Id,
            Purpose = purpose,
            CodeHash = HashCode(code, salt),
            Salt = salt,
            Destination = destination,
            CreatedAt = now,
            ExpiresAt = now + VerificationCode.Lifetime
        };

        db.VerificationCodes.Add(entry);
        await db.SaveChangesAsync(cancellationToken);

        await (purpose switch
        {
            VerificationPurpose.EpostaDogrulama =>
                sender.SendEmailConfirmationCodeAsync(destination, code, cancellationToken),
            VerificationPurpose.IkiAdimliGiris =>
                sender.SendTwoFactorCodeAsync(destination, code, cancellationToken),
            _ => sender.SendPasswordResetCodeAsync(destination, code, cancellationToken)
        });

        return new VerificationTicket(entry.Id, masked, now + VerificationCode.ResendDelay);
    }

    /// <summary>
    /// Kodu doğrular ve bileti işaretler. Amaç da denetlenir: giriş kodu şifre
    /// sıfırlamada kullanılamaz.
    /// </summary>
    private async Task<Result<VerificationCode>> RedeemCodeAsync(
        Guid codeId, string code, VerificationPurpose purpose, CancellationToken cancellationToken)
    {
        const string Invalid = "Kod hatalı ya da süresi dolmuş. Yeniden gönderelim mi?";

        var entry = await db.VerificationCodes.FirstOrDefaultAsync(c => c.Id == codeId, cancellationToken);

        if (entry is null || entry.Purpose != purpose || !entry.IsUsable(DateTime.UtcNow))
        {
            return Result<VerificationCode>.Failure(Invalid);
        }

        entry.AttemptCount++;

        if (!VerifyCode(code, entry.Salt, entry.CodeHash))
        {
            await db.SaveChangesAsync(cancellationToken);

            return Result<VerificationCode>.Failure(entry.AttemptCount >= VerificationCode.MaxAttempts
                ? "Çok fazla denedin. Baştan kod iste."
                : Invalid);
        }

        entry.VerifiedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return Result<VerificationCode>.Success(entry);
    }

    /// <summary>
    /// Kod ekranında gösterilecek hâli. Hedef tam olarak yazılmaz: hesabın e-postasını
    /// ya da telefonunu, kodu isteyen herkese açık etmemek için maskelenir.
    /// </summary>
    private static string MaskDestination(string destination)
    {
        var normalized = TurkishPhone.Normalize(destination);

        if (normalized is not null)
        {
            return TurkishPhone.Mask(normalized);
        }

        // E-posta maskesi: ilk iki harf görünür, gerisi yıldız ("ya****@gmail.com").
        var at = destination.IndexOf('@', StringComparison.Ordinal);

        if (at <= 0)
        {
            return destination;
        }

        var name = destination[..at];
        var visible = name.Length <= 2 ? name : name[..2];

        return $"{visible}{new string('*', Math.Max(1, name.Length - visible.Length))}{destination[at..]}";
    }

    // — e-posta doğrulama —

    /// <summary>
    /// Kayıt sonrası (ve doğrulanmamış hesapla girişte) e-posta kodu gönderir.
    /// Hesap yoksa da bilet döner — hangi e-postanın kayıtlı olduğu denemeyle öğrenilemesin.
    /// </summary>
    public async Task<VerificationTicket> RequestEmailConfirmationAsync(
        string email, CancellationToken cancellationToken = default)
    {
        var typed = email.Trim();
        var user = await users.FindByEmailAsync(typed);

        if (user is null || user.EmailConfirmed)
        {
            return new VerificationTicket(
                Guid.NewGuid(), MaskDestination(typed), DateTime.UtcNow + VerificationCode.ResendDelay);
        }

        return await IssueCodeAsync(user, VerificationPurpose.EpostaDogrulama, user.Email!, cancellationToken);
    }

    /// <summary>Kodu doğrular ve hesabı açar. Başarılıysa kullanıcı doğrudan oturum açar.</summary>
    public async Task<Result> ConfirmEmailAsync(
        Guid codeId, string code, CancellationToken cancellationToken = default)
    {
        var redeemed = await RedeemCodeAsync(
            codeId, code, VerificationPurpose.EpostaDogrulama, cancellationToken);

        if (!redeemed.Succeeded || redeemed.Value is not { } entry)
        {
            return Result.Failure(redeemed.Errors.ToArray());
        }

        var user = await users.FindByIdAsync(entry.UserId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        user.EmailConfirmed = true;
        var updated = await users.UpdateAsync(user);

        if (!updated.Succeeded)
        {
            return Result.Failure(updated.Errors.Select(e => e.Description).ToArray());
        }

        entry.ConsumedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        // Doğrulama biter bitmez oturum açılır; kullanıcıyı tekrar giriş formuna yollamaya gerek yok.
        await signIn.SignInAsync(user, isPersistent: false);

        return Result.Success();
    }

    // — iki adımlı giriş —

    /// <summary>Girişin ikinci adımı için kod gönderir.</summary>
    public async Task<VerificationTicket?> RequestTwoFactorCodeAsync(
        Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        return user?.Email is null
            ? null
            : await IssueCodeAsync(user, VerificationPurpose.IkiAdimliGiris, user.Email, cancellationToken);
    }

    /// <summary>Kodu doğrular ve oturumu açar.</summary>
    public async Task<Result> VerifyTwoFactorAsync(
        Guid codeId, string code, bool rememberMe, CancellationToken cancellationToken = default)
    {
        var redeemed = await RedeemCodeAsync(
            codeId, code, VerificationPurpose.IkiAdimliGiris, cancellationToken);

        if (!redeemed.Succeeded || redeemed.Value is not { } entry)
        {
            return Result.Failure(redeemed.Errors.ToArray());
        }

        var user = await users.FindByIdAsync(entry.UserId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        entry.ConsumedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await signIn.SignInAsync(user, rememberMe);

        return Result.Success();
    }

    // Açma/kapama ucu bilerek yok: iki adımlı giriş zorunlu. Kapatılabilir bir uç
    // bırakmak "zorunlu" demenin karşılığını boşa çıkarırdı.

    // — şifre değiştirme (oturum açıkken) —

    /// <summary>
    /// Profilden şifre değiştirir. Sıfırlama akışından farkı: kimlik e-posta koduyla değil
    /// <b>mevcut şifreyle</b> kanıtlanır — bilgisayarı açık unutulmuş bir hesap ele geçirilmesin.
    ///
    /// Şifre değişince güvenlik damgası da yenilenir; diğer cihazlardaki oturumlar düşer,
    /// bu oturum ise yeniden imzalanarak açık kalır.
    /// </summary>
    public async Task<Result> ChangePasswordAsync(
        Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        var changed = await users.ChangePasswordAsync(user, currentPassword, newPassword);

        if (!changed.Succeeded)
        {
            // Identity yanlış şifreyi "PasswordMismatch" ile bildiriyor; kullanıcıya
            // hangi alanın yanlış olduğunu açıkça söyleyelim.
            return changed.Errors.Any(e => e.Code == "PasswordMismatch")
                ? Result.Failure("Mevcut şifren hatalı.")
                : Result.Failure(changed.Errors.Select(e => e.Description).ToArray());
        }

        await users.UpdateSecurityStampAsync(user);
        await signIn.RefreshSignInAsync(user);

        return Result.Success();
    }

    // — şifre sıfırlama (2c) —

    /// <summary>1. adım: kodu iste. Hesap yoksa da bilet üretilir; hesap varlığı sızmaz.</summary>
    public async Task<VerificationTicket> RequestPasswordResetAsync(
        string emailOrPhone, CancellationToken cancellationToken = default)
    {
        var typed = emailOrPhone.Trim();
        var user = await FindAsync(typed);

        if (user is null)
        {
            return new VerificationTicket(
                Guid.NewGuid(), MaskDestination(typed), DateTime.UtcNow + VerificationCode.ResendDelay);
        }

        return await IssueCodeAsync(user, VerificationPurpose.SifreSifirlama, typed, cancellationToken);
    }

    /// <summary>2. adım: 6 haneli kodu doğrula.</summary>
    public async Task<Result> VerifyResetCodeAsync(Guid resetId, string code, CancellationToken cancellationToken = default)
    {
        var redeemed = await RedeemCodeAsync(
            resetId, code, VerificationPurpose.SifreSifirlama, cancellationToken);

        return redeemed.Succeeded ? Result.Success() : Result.Failure(redeemed.Errors.ToArray());
    }

    /// <summary>3. adım: yeni şifre. Bilet tek kullanımlıktır.</summary>
    public async Task<Result> ResetPasswordAsync(Guid resetId, string password, CancellationToken cancellationToken = default)
    {
        var entry = await db.VerificationCodes.FirstOrDefaultAsync(c => c.Id == resetId, cancellationToken);

        if (entry is null || entry.VerifiedAt is null || !entry.IsUsable(DateTime.UtcNow))
        {
            return Result.Failure("Bu sıfırlama isteği artık geçerli değil. Baştan başlayalım.");
        }

        var user = await users.FindByIdAsync(entry.UserId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, password);

        if (!result.Succeeded)
        {
            return Result.Failure(result.Errors.Select(e => e.Description).ToArray());
        }

        // Diğer cihazlardaki oturumlar düşsün (2c: "Bu cihaz dışındaki oturumlar kapatılacak").
        await users.UpdateSecurityStampAsync(user);

        entry.ConsumedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // — profil —

    /// <summary>Kullanıcının kendi profil sayfası — iletişim bilgileri dahil, yalnız sahibine.</summary>
    public async Task<OwnProfile?> GetProfileAsync(Guid userId)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return null;
        }

        var name = DisplayNameOf(user.DisplayName, user.UserName);

        return new OwnProfile(
            user.Id,
            name,
            Initials(name),
            user.Email,
            user.PhoneNumber,
            user.IsPhoneVerified && user.PhoneNumberConfirmed,
            user.Bio,
            user.City,
            user.District,
            user.CreatedAt,
            AvatarUrlOf(user.AvatarKey, ImageSize.Card),
            user.EmailConfirmed);
    }

    /// <summary>
    /// Hesap ekranlarının ortak sol sütunu. İlanlarım/favorilerim/mesajlarım da aynı sütunu
    /// bastığı için sayaçlar burada tek yerden okunur.
    /// </summary>
    public async Task<ProfileNavViewModel?> GetNavAsync(
        Guid userId, string active, CancellationToken cancellationToken = default)
    {
        var user = await users.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.DisplayName, u.UserName, u.CreatedAt, u.AvatarKey })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        var name = DisplayNameOf(user.DisplayName, user.UserName);

        return new ProfileNavViewModel(
            user.Id,
            name,
            Initials(name),
            AvatarUrlOf(user.AvatarKey, ImageSize.Thumb),
            user.CreatedAt,
            await db.Listings.CountAsync(
                l => l.SellerId == userId && l.Status == ListingStatus.Yayinda, cancellationToken),
            await db.Favorites.CountAsync(f => f.UserId == userId, cancellationToken),
            await db.Favorites.CountAsync(
                f => f.UserId == userId && f.PriceChangedAt != null, cancellationToken),
            active,
            await db.Notifications.CountAsync(
                n => n.UserId == userId && n.ReadAt == null, cancellationToken));
    }

    /// <summary>E-posta/telefon değişikliği ayrı doğrulama akışı ister — burada yok.</summary>
    public async Task<Result> UpdateProfileAsync(Guid userId, ProfileEditViewModel form)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        user.DisplayName = form.DisplayName.Trim();
        user.Bio = Trimmed(form.Bio);
        user.City = Trimmed(form.City);
        user.District = Trimmed(form.District);

        var result = await users.UpdateAsync(user);

        return result.Succeeded
            ? Result.Success()
            : Result.Failure(result.Errors.Select(e => e.Description).ToArray());
    }

    /// <summary>
    /// Profil fotoğrafını değiştirir ve yenisinin adresini döndürür.
    /// Önceki dosya diskten silinir — kimsenin bakmadığı türevler birikmesin.
    /// </summary>
    public async Task<Result<string>> SaveAvatarAsync(
        Guid userId, Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result<string>.Failure("Hesap bulunamadı.");
        }

        StoredImage stored;

        try
        {
            stored = await storage.SaveAsync(content, fileName, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Result<string>.Failure("Bu dosyayı okuyamadık. JPEG, PNG veya WebP dener misin?");
        }

        var previous = user.AvatarKey;
        user.AvatarKey = stored.StorageKey;

        var result = await users.UpdateAsync(user);

        if (!result.Succeeded)
        {
            // Kayıt tutmadıysa yeni dosya yetim kalır — hemen temizle.
            await storage.DeleteAsync(stored.StorageKey, cancellationToken);

            return Result<string>.Failure(result.Errors.Select(e => e.Description).ToArray());
        }

        if (previous is not null)
        {
            await storage.DeleteAsync(previous, cancellationToken);
        }

        return Result<string>.Success(storage.GetUrl(stored.StorageKey, ImageSize.Card));
    }

    public async Task<Result> RemoveAvatarAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        if (user is null)
        {
            return Result.Failure("Hesap bulunamadı.");
        }

        var previous = user.AvatarKey;

        if (previous is null)
        {
            return Result.Success();
        }

        user.AvatarKey = null;

        var result = await users.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return Result.Failure(result.Errors.Select(e => e.Description).ToArray());
        }

        await storage.DeleteAsync(previous, cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Satıcı kartı, sohbet listesi gibi ekranlar için kullanıcı özetleri.
    /// Bulunamayan kimlikler sözlükte yer almaz — çağıran yedek değerini kendisi seçer.
    /// </summary>
    /// <param name="avatarSize">
    /// Profil fotoğrafının türev boyu. Listelerdeki 34–44 px halkalara Thumb yeter;
    /// 1g'nin 82 px künyesi Card ister — yoksa iki katlı ekranda bulanık görünür.
    /// </param>
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetUserSummariesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default,
        ImageSize avatarSize = ImageSize.Thumb)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }

        var rows = await users.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new
            {
                u.Id, u.DisplayName, u.UserName, u.CreatedAt, u.LastSeenAt, u.City, u.District, u.Bio, u.AvatarKey
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            u => u.Id,
            u =>
            {
                var name = DisplayNameOf(u.DisplayName, u.UserName);
                return new UserSummary(
                    u.Id, name, Initials(name), u.CreatedAt, u.LastSeenAt, u.City, u.District, u.Bio,
                    AvatarUrlOf(u.AvatarKey, avatarSize));
            });
    }

    // — yardımcılar —

    private async Task<ApplicationUser?> FindAsync(string emailOrPhone)
    {
        var phone = TurkishPhone.Normalize(emailOrPhone);

        if (phone is not null)
        {
            return await users.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone);
        }

        return await users.FindByEmailAsync(emailOrPhone) ?? await users.FindByNameAsync(emailOrPhone);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Fotoğrafı olmayan kullanıcıda null döner — ekranlar baş harflere düşer.</summary>
    private string? AvatarUrlOf(string? avatarKey, ImageSize size) =>
        avatarKey is null ? null : storage.GetUrl(avatarKey, size);

    private static string DisplayNameOf(string? displayName, string? userName) =>
        string.IsNullOrWhiteSpace(displayName) ? userName ?? "Kullanıcı" : displayName;

    /// <summary>"Zeynep Kaya" → "ZK". Tek kelimede ilk iki harf.</summary>
    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
            _ => string.Concat(char.ToUpperInvariant(parts[0][0]), char.ToUpperInvariant(parts[^1][0]))
        };
    }

    /// <summary>000000–999999 arası, kriptografik olarak güvenli kod.</summary>
    private static string CreateCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    /// <summary>
    /// 6 haneli kodun entropisi düşüktür; deneme sayısı ve süre sınırı asıl korumadır.
    /// Yine de kod düz metin saklanmaz — rastgele tuzla HMAC-SHA256 özeti tutulur.
    /// </summary>
    private static byte[] HashCode(string code, byte[] salt)
    {
        using var hmac = new HMACSHA256(salt);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(code));
    }

    private static bool VerifyCode(string code, byte[] salt, byte[] expectedHash) =>
        CryptographicOperations.FixedTimeEquals(HashCode(code, salt), expectedHash);
}
