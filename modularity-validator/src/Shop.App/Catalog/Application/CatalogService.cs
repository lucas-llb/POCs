using Shop.Catalog.Domain;
using Shop.Contracts;

namespace Shop.Catalog.Application;

public sealed class CatalogService(IProductRepository repository) : IProductCatalog
{
    public async Task<ProductDto?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var product = await repository.FindAsync(id, cancellationToken);
        return product is null ? null : ToDto(product);
    }

    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var products = await repository.GetAllAsync(cancellationToken);
        return products.Select(ToDto).ToList();
    }

    public async Task<ProductDto> AddAsync(
        string name,
        decimal price,
        CancellationToken cancellationToken = default)
    {
        var product = Product.Create(name, price);
        await repository.AddAsync(product, cancellationToken);
        return ToDto(product);
    }

    private static ProductDto ToDto(Product product) =>
        new(product.Id, product.Name, product.Price);
}
