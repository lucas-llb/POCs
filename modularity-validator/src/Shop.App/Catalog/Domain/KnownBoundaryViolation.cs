using Shop.Orders.Domain;

namespace Shop.Catalog.Domain;

// INTENTIONAL FAILURE — kept in the repository as proof that the validator rejects a real
// production violation. `dotnet test` is expected to be red because of this file.
// Delete this file to make the architecture suite green again.
public sealed class KnownBoundaryViolation
{
    public Order? Order { get; set; }
}
