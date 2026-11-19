using System.Globalization;
using Shop.Catalog.Application;
using Shop.Catalog.Infrastructure;
using Shop.Contracts;
using Shop.Orders.Application;
using Shop.Orders.Infrastructure;
using Shop.Payments.Application;
using Shop.Payments.Infrastructure;

var dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
Directory.CreateDirectory(dataDirectory);

// Keep the demo deterministic: each run starts from an empty ledger.
foreach (var file in Directory.GetFiles(dataDirectory))
{
    File.Delete(file);
}

IProductCatalog catalog = new CatalogService(
    new JsonProductRepository(Path.Combine(dataDirectory, "catalog.json")));

IPaymentGateway payments = new PaymentService(
    new FakePaymentProcessor(),
    new JsonPaymentLedger(Path.Combine(dataDirectory, "payments.json")));

var orders = new OrderService(
    catalog,
    payments,
    new InMemoryOrderRepository());

var keyboard = await catalog.AddAsync("Mechanical Keyboard", 129.99m);
var monitor = await catalog.AddAsync("27-inch Monitor", 349.00m);

var approvedOrder = await orders.PlaceAsync(
    Guid.NewGuid(),
    [(keyboard.Id, 2), (monitor.Id, 1)]);

var declinedOrder = await orders.PlaceAsync(
    Guid.NewGuid(),
    [(monitor.Id, 40)]);

Console.WriteLine(
    $"Order {approvedOrder.Id}: {approvedOrder.Status} (total {Format(approvedOrder.Total)})");
Console.WriteLine(
    $"Order {declinedOrder.Id}: {declinedOrder.Status} (total {Format(declinedOrder.Total)})");

var products = await catalog.GetAllAsync();
Console.WriteLine($"Products: {string.Join(", ", products.Select(product => product.Name))}");

static string Format(decimal amount) =>
    $"${amount.ToString("N2", CultureInfo.InvariantCulture)}";
