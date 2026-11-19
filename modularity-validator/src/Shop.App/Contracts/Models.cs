namespace Shop.Contracts;

public sealed record ProductDto(Guid Id, string Name, decimal Price);

public sealed record PaymentRequest(Guid OrderId, decimal Amount, string Currency = "USD");

public sealed record PaymentResult(
    bool Succeeded,
    string? TransactionId,
    string? FailureReason);
