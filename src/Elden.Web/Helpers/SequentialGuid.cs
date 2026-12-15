namespace Elden.Web.Helpers;

/// <summary>
/// SQL Server'ın uniqueidentifier sıralamasına uygun, artan Guid üretir.
/// Rastgele Guid birincil anahtarlar kümelenmiş indekste sayfa bölünmesine yol açar;
/// bu üretici sıralamada belirleyici olan son 6 baytı artan bir sayaçla doldurur.
/// </summary>
public static class SequentialGuid
{
    private static long _counter = DateTime.UtcNow.Ticks;

    public static Guid Create()
    {
        var guidBytes = Guid.NewGuid().ToByteArray();
        var counterBytes = BitConverter.GetBytes(Interlocked.Increment(ref _counter));

        if (!BitConverter.IsLittleEndian)
        {
            Array.Reverse(counterBytes);
        }

        // SQL Server uniqueidentifier'ı 10–15, ardından 8–9 baytlarına göre sıralar.
        guidBytes[08] = counterBytes[1];
        guidBytes[09] = counterBytes[0];
        guidBytes[10] = counterBytes[7];
        guidBytes[11] = counterBytes[6];
        guidBytes[12] = counterBytes[5];
        guidBytes[13] = counterBytes[4];
        guidBytes[14] = counterBytes[3];
        guidBytes[15] = counterBytes[2];

        return new Guid(guidBytes);
    }
}
