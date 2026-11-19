using System.Text.Json;
using Shop.Catalog.Domain;

namespace Shop.Catalog.Infrastructure;

public sealed class JsonProductRepository : IProductRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<Product> _products;

    public JsonProductRepository(string path)
    {
        _path = path;
        _products = Load(path);
    }

    public Task<Product?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        lock (_products)
        {
            return Task.FromResult(_products.FirstOrDefault(product => product.Id == id));
        }
    }

    public Task<IReadOnlyList<Product>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        lock (_products)
        {
            return Task.FromResult<IReadOnlyList<Product>>(_products.ToList());
        }
    }

    public async Task AddAsync(
        Product product,
        CancellationToken cancellationToken = default)
    {
        lock (_products)
        {
            _products.Add(product);
        }

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            await PersistAsync(cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task PersistAsync(CancellationToken cancellationToken)
    {
        List<ProductRecord> snapshot;
        lock (_products)
        {
            snapshot = _products.Select(ProductRecord.From).ToList();
        }

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(
            _path,
            JsonSerializer.Serialize(snapshot, JsonOptions),
            cancellationToken);
    }

    private static List<Product> Load(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        var records =
            JsonSerializer.Deserialize<List<ProductRecord>>(File.ReadAllText(path)) ?? [];

        return records
            .Select(record => Product.Rehydrate(record.Id, record.Name, record.Price))
            .ToList();
    }

    private sealed record ProductRecord(Guid Id, string Name, decimal Price)
    {
        public static ProductRecord From(Product product) =>
            new(product.Id, product.Name, product.Price);
    }
}
