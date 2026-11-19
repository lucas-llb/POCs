namespace Shop.Contracts;

public interface IProductCatalog
{
    Task<ProductDto?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ProductDto> AddAsync(
        string name,
        decimal price,
        CancellationToken cancellationToken = default);
}
