namespace Shop.Payments.Domain;

public sealed class Payment
{
    private Payment(Guid id, Guid orderId, decimal amount)
    {
        Id = id;
        OrderId = orderId;
        Amount = amount;
    }

    public Guid Id { get; }

    public Guid OrderId { get; }

    public decimal Amount { get; }

    public PaymentStatus Status { get; private set; } = PaymentStatus.Pending;

    public string? TransactionId { get; private set; }

    public static Payment Create(Guid orderId, decimal amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount),
                "A payment amount must be positive.");
        }

        return new Payment(Guid.NewGuid(), orderId, amount);
    }

    public void Complete(bool approved, string? transactionId)
    {
        Status = approved ? PaymentStatus.Approved : PaymentStatus.Declined;
        TransactionId = transactionId;
    }
}

public enum PaymentStatus
{
    Pending,
    Approved,
    Declined,
}
