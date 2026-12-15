using Elden.Web.Helpers;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace Elden.Web.Services;

/// <summary>Kartlarda, künyede ve sohbette kullanılan üç türev boy. Değer = uzun kenar (px).</summary>
public enum ImageSize
{
    Thumb = 96,
    Card = 480,
    Detail = 1200
}

public record StoredImage(string StorageKey, int Width, int Height);

public class ImageStorageOptions
{
    /// <summary>Dosyaların yazılacağı kök klasör (wwwroot altında).</summary>
    public string RootPath { get; set; } = "";

    /// <summary>Tarayıcının gördüğü ön ek.</summary>
    public string PublicPrefix { get; set; } = "/yuklenen";

    public int MaxBytes { get; set; } = 12 * 1024 * 1024;
}

/// <summary>
/// Görselleri yerel diske yazar. Her yükleme dört WebP üretir: 96/480/1200 ve orijinal ölçü.
/// Kod çözme, boyutlandırma ve WebP kodlama SkiaSharp (MIT) ile yapılır.
/// S3 uyumlu bir depoya geçilecekse yalnızca bu sınıfın gövdesi değişir.
/// </summary>
public class ImageStorage(IOptions<ImageStorageOptions> options)
{
    private const int WebpQuality = 82;

    private readonly ImageStorageOptions _options = options.Value;

    private static readonly ImageSize[] Sizes = [ImageSize.Thumb, ImageSize.Card, ImageSize.Detail];

    // Küçültmede doğrusal süzme + mipmap: türevler pürüzsüz kalır.
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public async Task<StoredImage> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        // Anahtar tarih klasörüne yazılır: bir klasörde birikmesin.
        var now = DateTime.UtcNow;
        var key = $"{now:yyyy}/{now:MM}/{SequentialGuid.Create():N}";

        try
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);

            if (buffer.Length > _options.MaxBytes)
            {
                throw new InvalidOperationException("Dosya çok büyük.");
            }

            // Yalnızca gerçekten görsel olan dosyalar geçer — uzantıya güvenilmez.
            using var image = SKBitmap.Decode(buffer.ToArray())
                ?? throw new InvalidOperationException("Dosya bir görsel olarak okunamadı.");

            var directory = Path.GetDirectoryName(Path.Combine(_options.RootPath, key.Replace('/', Path.DirectorySeparatorChar)))!;
            Directory.CreateDirectory(directory);

            foreach (var size in Sizes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var target = (int)size;

                // Küçük görseli büyütme: kaynak zaten hedeften küçükse olduğu gibi yazılır.
                // Aksi hâlde bulanık ve gereksiz büyük dosyalar üretilir.
                var needsResize = image.Width > target || image.Height > target;

                if (needsResize)
                {
                    using var variant = Resize(image, target);
                    await WriteWebpAsync(variant, PathFor(key, size), cancellationToken);
                }
                else
                {
                    await WriteWebpAsync(image, PathFor(key, size), cancellationToken);
                }
            }

            await WriteWebpAsync(image, PathFor(key, null), cancellationToken);

            return new StoredImage(key, image.Width, image.Height);
        }
        catch
        {
            // İstek yarıda kesilirse o ana kadar üretilmiş WebP türevleri sahipsiz kalmasın.
            await DeleteAsync(key, CancellationToken.None);
            throw;
        }
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        foreach (var size in Sizes.Cast<ImageSize?>().Append(null))
        {
            var path = PathFor(storageKey, size);

            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        return Task.CompletedTask;
    }

    public string GetUrl(string storageKey, ImageSize size) =>
        $"{_options.PublicPrefix}/{storageKey}-{(int)size}.webp";

    /// <summary>En boy oranını koruyarak uzun kenarı <paramref name="target"/> piksele indirir.</summary>
    private static SKBitmap Resize(SKBitmap source, int target)
    {
        var scale = Math.Min((double)target / source.Width, (double)target / source.Height);
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));

        return source.Resize(new SKImageInfo(width, height, source.ColorType, source.AlphaType), Sampling)
            ?? throw new InvalidOperationException("Görsel boyutlandırılamadı.");
    }

    private static async Task WriteWebpAsync(SKBitmap bitmap, string path, CancellationToken cancellationToken)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Webp, WebpQuality)
            ?? throw new InvalidOperationException("Görsel WebP olarak kodlanamadı.");

        await using var file = File.Create(path);
        await file.WriteAsync(data.AsSpan().ToArray(), cancellationToken);
    }

    private string PathFor(string key, ImageSize? size)
    {
        var suffix = size is { } value ? $"-{(int)value}" : "-orijinal";
        var relative = (key + suffix + ".webp").Replace('/', Path.DirectorySeparatorChar);

        return Path.Combine(_options.RootPath, relative);
    }
}
