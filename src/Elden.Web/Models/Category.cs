namespace Elden.Web.Models;

/// <summary>Ağaç yapılı kategori (Elektronik → Telefon → Akıllı telefon).</summary>
public class Category : Entity
{
    public required string Name { get; set; }

    /// <summary>Rotalarda kullanılan Türkçe slug: "elektronik/telefon".</summary>
    public required string Slug { get; set; }

    /// <summary>Phosphor ikon adı, örn. "device-mobile".</summary>
    public string? Icon { get; set; }

    public Guid? ParentId { get; set; }
    public Category? Parent { get; set; }
    public ICollection<Category> Children { get; set; } = [];

    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
