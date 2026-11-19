using System.Text.Json;

namespace Shop.Payments.Domain;

/// <summary>
/// Intentional violation: the domain layer depends on a serialization framework.
/// </summary>
public sealed class SneakyJsonUser
{
    public JsonSerializerOptions? Options { get; set; }
}
