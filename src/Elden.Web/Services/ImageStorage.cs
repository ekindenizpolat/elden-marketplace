using Elden.Web.Helpers;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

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
/// S3 uyumlu bir depoya geçilecekse yalnızca bu sınıfın gövdesi değişir.
/// </summary>
public class ImageStorage(IOptions<ImageStorageOptions> options)
{
    private readonly ImageStorageOptions _options = options.Value;

    private static readonly ImageSize[] Sizes = [ImageSize.Thumb, ImageSize.Card, ImageSize.Detail];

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

            buffer.Position = 0;

        // Yalnızca gerçekten görsel olan dosyalar geçer — uzantıya güvenilmez.
            using var image = await Image.LoadAsync(buffer, cancellationToken);

            var directory = Path.GetDirectoryName(Path.Combine(_options.RootPath, key.Replace('/', Path.DirectorySeparatorChar)))!;
            Directory.CreateDirectory(directory);

            var encoder = new WebpEncoder { Quality = 82 };

            foreach (var size in Sizes)
            {
                var target = (int)size;

            // Küçük görseli büyütme: kaynak zaten hedeften küçükse olduğu gibi yazılır.
            // Aksi hâlde bulanık ve gereksiz büyük dosyalar üretilir.
                var needsResize = image.Width > target || image.Height > target;

                using var variant = needsResize
                    ? image.Clone(context => context.Resize(new ResizeOptions
                    {
                        Size = new Size(target, target),
                        Mode = ResizeMode.Max
                    }))
                    : image.Clone(_ => { });

                await variant.SaveAsync(PathFor(key, size), encoder, cancellationToken);
            }

            await image.SaveAsync(PathFor(key, null), encoder, cancellationToken);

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

    private string PathFor(string key, ImageSize? size)
    {
        var suffix = size is { } value ? $"-{(int)value}" : "-orijinal";
        var relative = (key + suffix + ".webp").Replace('/', Path.DirectorySeparatorChar);

        return Path.Combine(_options.RootPath, relative);
    }
}
