namespace Elden.Web.Models;

/// <summary>Kategoriye özel serbest alan: "Malzeme = Meşe", "Ölçü = 120x60 cm".</summary>
public class ListingAttribute : Entity
{
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public required string Name { get; set; }
    public required string Value { get; set; }
    public int Order { get; set; }
}
