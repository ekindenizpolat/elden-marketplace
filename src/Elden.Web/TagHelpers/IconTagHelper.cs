using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Elden.Web.TagHelpers;

/// <summary>
/// Phosphor ikonu basar: &lt;icon name="heart" size="20" /&gt;.
/// Sprite wwwroot/icons/phosphor.svg — tasarımda kullanılan ikonlar (Phosphor "regular").
/// Sprite'ta olmayan bir ad boş bir &lt;svg&gt; basar: yeni ikon gerekince sprite'a eklenir.
/// Etiket verilmezse ikon dekoratiftir (aria-hidden); ikon düğmelerinde
/// erişilebilir adı düğmenin kendi aria-label'ı taşır.
/// </summary>
[HtmlTargetElement("icon", TagStructure = TagStructure.WithoutEndTag)]
public class IconTagHelper : TagHelper
{
    private const string SpritePath = "/icons/phosphor.svg";

    /// <summary>Sprite'taki ikon adı, "ph-" öneki olmadan: "heart", "map-pin", "star-fill".</summary>
    public required string Name { get; set; }

    /// <summary>Kenar uzunluğu (px). Tasarımdaki ikonlar 14–24 arası.</summary>
    public int Size { get; set; } = 20;

    /// <summary>Dolu verilirse ikon anlam taşır ve ekran okuyucuya bu metinle duyurulur.</summary>
    public string? Label { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;

        output.Attributes.SetAttribute("width", Size);
        output.Attributes.SetAttribute("height", Size);
        output.Attributes.SetAttribute("focusable", "false");

        var existingClass = output.Attributes["class"]?.Value?.ToString();
        output.Attributes.SetAttribute(
            "class",
            string.IsNullOrEmpty(existingClass) ? "icon" : $"icon {existingClass}");

        if (string.IsNullOrWhiteSpace(Label))
        {
            output.Attributes.SetAttribute("aria-hidden", "true");
        }
        else
        {
            output.Attributes.SetAttribute("role", "img");
            output.Attributes.SetAttribute("aria-label", Label);
        }

        var icon = UrlEncoder.Default.Encode(Name);
        output.Content.SetHtmlContent($"""<use href="{SpritePath}#ph-{icon}"></use>""");
    }
}
