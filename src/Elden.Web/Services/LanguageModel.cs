using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elden.Web.Helpers;
using Microsoft.Extensions.Options;

namespace Elden.Web.Services;

/// <summary>
/// Öneri modeli ayarları (<c>appsettings.json</c> → <c>Suggestions</c>).
/// Sağlayıcılar kendi bölümlerini taşır; <see cref="Provider"/> hangisinin bağlanacağını
/// söyler, böylece ikisi arasında tek kelimeyle gidip gelinir.
/// </summary>
public class LanguageModelOptions
{
    public const string Section = "Suggestions";

    /// <summary>"Ollama" (yerel) ya da "Gemini" (bulut).</summary>
    public string Provider { get; set; } = "Ollama";

    /// <summary>Yerel model yavaş cevap verebilir; ilk çağrı modeli belleğe de alır.</summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>Düşük sıcaklık: öneri her seferinde yeniden icat edilmesin.</summary>
    public double Temperature { get; set; } = 0.4;

    public OllamaOptions Ollama { get; set; } = new();

    public GeminiOptions Gemini { get; set; } = new();

    public class OllamaOptions
    {
        public string BaseUrl { get; set; } = "http://localhost:11434";

        /// <summary>Model etiketi — <c>ollama list</c> çıktısındaki adla birebir.</summary>
        public string Model { get; set; } = "gemma3:12b";
    }

    public class GeminiOptions
    {
        public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";

        public string Model { get; set; } = "gemini-3.6-flash";

        /// <summary>
        /// Anahtar <c>appsettings.json</c>'a yazılmaz — o dosya depoda izleniyor.
        /// Yeri: <c>dotnet user-secrets set "Suggestions:Gemini:ApiKey" "..."</c>
        /// ya da <c>Suggestions__Gemini__ApiKey</c> ortam değişkeni.
        /// </summary>
        public string ApiKey { get; set; } = "";
    }
}

/// <summary>
/// Metin üreten model. Sağlayıcıdan bağımsız tek çağrı: istem gider, JSON gövde döner.
/// Modele ulaşılamazsa hata döner — öneri uydurulmaz, ekran yalnızca hatayı söyler.
/// </summary>
public interface ILanguageModel
{
    /// <summary>Modelden JSON döndürmesini ister; gövde çözümlenmeden ham metin olarak verilir.</summary>
    Task<Result<string>> CompleteJsonAsync(
        string systemPrompt, string userPrompt, CancellationToken cancellationToken = default);
}

/// <summary>Modele ulaşılamadığında kullanıcıya gösterilen tek metin.</summary>
internal static class LanguageModelErrors
{
    public const string Unreachable = "Öneri servisine şu an ulaşılamıyor. Biraz sonra tekrar dene.";
}

/// <summary>
/// Yerel Ollama uygulaması (<c>POST /api/chat</c>, <c>stream:false</c>, <c>format:"json"</c>).
/// </summary>
public class OllamaLanguageModel(
    HttpClient http, IOptions<LanguageModelOptions> options, ILogger<OllamaLanguageModel> logger) : ILanguageModel
{
    private readonly LanguageModelOptions settings = options.Value;

    public async Task<Result<string>> CompleteJsonAsync(
        string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
    {
        var request = new ChatRequest(
            settings.Ollama.Model,
            [new Message("system", systemPrompt), new Message("user", userPrompt)],
            Stream: false,
            Format: "json",
            Options: new Tuning(settings.Temperature));

        try
        {
            var response = await http.PostAsJsonAsync("/api/chat", request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "Ollama {Status} döndü ({Model}): {Detail}",
                    (int)response.StatusCode, settings.Ollama.Model, detail);

                return Result<string>.Failure(LanguageModelErrors.Unreachable);
            }

            var body = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken);
            var content = body?.Message?.Content;

            return string.IsNullOrWhiteSpace(content)
                ? Result<string>.Failure(LanguageModelErrors.Unreachable)
                : Result<string>.Success(content);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Kullanıcı isteğini iptal ettiyse sessiz kal; gerisi ulaşılamama hâlidir.
            cancellationToken.ThrowIfCancellationRequested();

            logger.LogWarning(exception, "Ollama'ya ulaşılamadı ({BaseUrl}).", settings.Ollama.BaseUrl);

            return Result<string>.Failure(LanguageModelErrors.Unreachable);
        }
    }

    private record ChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<Message> Messages,
        [property: JsonPropertyName("stream")] bool Stream,
        [property: JsonPropertyName("format")] string Format,
        [property: JsonPropertyName("options")] Tuning Options);

    private record Message(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);

    private record Tuning([property: JsonPropertyName("temperature")] double Temperature);

    private record ChatResponse([property: JsonPropertyName("message")] Message? Message);
}

/// <summary>
/// Google Gemini uygulaması
/// (<c>POST /v1beta/models/{model}:generateContent</c>, anahtar <c>x-goog-api-key</c> başlığında).
/// JSON kipi <c>responseMimeType</c> ile açılır; sistem istemi ayrı alanda gider.
/// </summary>
public class GeminiLanguageModel(
    HttpClient http, IOptions<LanguageModelOptions> options, ILogger<GeminiLanguageModel> logger) : ILanguageModel
{
    private readonly LanguageModelOptions settings = options.Value;

    public async Task<Result<string>> CompleteJsonAsync(
        string systemPrompt, string userPrompt, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.Gemini.ApiKey))
        {
            logger.LogWarning(
                "Gemini anahtarı tanımsız. user-secrets: Suggestions:Gemini:ApiKey");

            return Result<string>.Failure(LanguageModelErrors.Unreachable);
        }

        var request = new GenerateRequest(
            [new Content([new Part(userPrompt)])],
            new Content([new Part(systemPrompt)]),
            new Tuning(settings.Temperature, "application/json"));

        try
        {
            using var message = new HttpRequestMessage(
                HttpMethod.Post, $"/v1beta/models/{settings.Gemini.Model}:generateContent")
            {
                Content = JsonContent.Create(request)
            };

            // Anahtar başlıkta gider; sorgu dizesine konursa günlüklere ve tarayıcı
            // geçmişine sızar.
            message.Headers.Add("x-goog-api-key", settings.Gemini.ApiKey);

            var response = await http.SendAsync(message, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning(
                    "Gemini {Status} döndü ({Model}): {Detail}",
                    (int)response.StatusCode, settings.Gemini.Model, detail);

                return Result<string>.Failure(LanguageModelErrors.Unreachable);
            }

            var body = await response.Content.ReadFromJsonAsync<GenerateResponse>(cancellationToken);
            var text = body?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;

            return string.IsNullOrWhiteSpace(text)
                ? Result<string>.Failure(LanguageModelErrors.Unreachable)
                : Result<string>.Success(text);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();

            logger.LogWarning(exception, "Gemini'ye ulaşılamadı ({BaseUrl}).", settings.Gemini.BaseUrl);

            return Result<string>.Failure(LanguageModelErrors.Unreachable);
        }
    }

    private record GenerateRequest(
        [property: JsonPropertyName("contents")] IReadOnlyList<Content> Contents,
        [property: JsonPropertyName("systemInstruction")] Content SystemInstruction,
        [property: JsonPropertyName("generationConfig")] Tuning GenerationConfig);

    private record Content([property: JsonPropertyName("parts")] IReadOnlyList<Part>? Parts);

    private record Part([property: JsonPropertyName("text")] string? Text);

    private record Tuning(
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("responseMimeType")] string ResponseMimeType);

    private record GenerateResponse(
        [property: JsonPropertyName("candidates")] IReadOnlyList<Candidate>? Candidates);

    private record Candidate([property: JsonPropertyName("content")] Content? Content);
}
