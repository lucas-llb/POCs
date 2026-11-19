using Shop.Contracts;
using Shop.Orders.Domain;

namespace Shop.Orders.Application;

public sealed class OrderService(
    IProductCatalog catalog,
    IPaymentGateway payments,
    IOrderRepository orders)
{
    public async Task<Order> PlaceAsync(
        Guid customerId,
        IReadOnlyCollection<(Guid ProductId, int Quantity)> items,
        CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
        {
            throw new ArgumentException("An order needs at least one item.", nameof(items));
        }

        var lines = new List<OrderLine>(items.Count);
        foreach (var (productId, quantity) in items)
        {
            var product = await catalog.GetAsync(productId, cancellationToken)
                ?? throw new InvalidOperationException($"Product '{productId}' was not found.");

            lines.Add(new OrderLine(product.Id, product.Name, product.Price, quantity));
        }

        var order = Order.Create(customerId, lines);
        await orders.AddAsync(order, cancellationToken);

        var payment = await payments.ChargeAsync(
            new PaymentRequest(order.Id, order.Total),
            cancellationToken);

        if (payment.Succeeded)
        {
            order.MarkPaid(payment.TransactionId);
        }
        else
        {
            order.MarkPaymentFailed();
        }

        await orders.UpdateAsync(order, cancellationToken);
        return order;
    }
}
