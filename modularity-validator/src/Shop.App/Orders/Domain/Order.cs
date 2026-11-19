namespace Shop.Orders.Domain;

public sealed class Order
{
    private readonly List<OrderLine> _lines;

    private Order(Guid id, Guid customerId, IEnumerable<OrderLine> lines)
    {
        Id = id;
        CustomerId = customerId;
        _lines = lines.ToList();
    }

    public Guid Id { get; }

    public Guid CustomerId { get; }

    public IReadOnlyList<OrderLine> Lines => _lines;

    public decimal Total => _lines.Sum(line => line.UnitPrice * line.Quantity);

    public OrderStatus Status { get; private set; } = OrderStatus.PendingPayment;

    public string? PaymentReference { get; private set; }

    public static Order Create(Guid customerId, IEnumerable<OrderLine> lines)
    {
        var orderLines = lines.ToList();
        if (orderLines.Count == 0)
        {
            throw new ArgumentException("An order needs at least one line.", nameof(lines));
        }

        return new Order(Guid.NewGuid(), customerId, orderLines);
    }

    public void MarkPaid(string? paymentReference)
    {
        Status = OrderStatus.Paid;
        PaymentReference = paymentReference;
    }

    public void MarkPaymentFailed()
    {
        Status = OrderStatus.PaymentFailed;
    }
}

public sealed record OrderLine(
    Guid ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity);

public enum OrderStatus
{
    PendingPayment,
    Paid,
    PaymentFailed,
}
