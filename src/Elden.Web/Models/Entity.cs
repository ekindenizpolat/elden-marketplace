using Elden.Web.Helpers;

namespace Elden.Web.Models;

/// <summary>Guid kimlikli tüm kalıcı nesnelerin ortak tabanı.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = SequentialGuid.Create();
}

/// <summary>Oluşturulma/güncellenme zamanı tutulan nesneler. Zamanlar daima UTC.</summary>
public interface IAuditable
{
    DateTime CreatedAt { get; set; }
    DateTime? UpdatedAt { get; set; }
}
