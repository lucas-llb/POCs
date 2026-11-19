namespace Shop.Catalog.Domain;

public sealed class Product
{
    private Product(Guid id, string name, decimal price)
    {
        Id = id;
        Name = name;
        Price = price;
    }

    public Guid Id { get; }

    public string Name { get; }

    public decimal Price { get; }

    public static Product Create(string name, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A product needs a name.", nameof(name));
        }

        if (price <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(price),
                "A product price must be positive.");
        }

        return new Product(Guid.NewGuid(), name.Trim(), price);
    }

    public static Product Rehydrate(Guid id, string name, decimal price) =>
        new(id, name, price);
}
