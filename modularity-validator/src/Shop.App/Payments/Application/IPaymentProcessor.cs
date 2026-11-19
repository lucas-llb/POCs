namespace Shop.Payments.Application;

public sealed record PaymentProcessingResult(
    bool Approved,
    string? TransactionId,
    string? FailureReason);

public interface IPaymentProcessor
{
    Task<PaymentProcessingResult> ProcessAsync(
        Guid paymentId,
        decimal amount,
        CancellationToken cancellationToken = default);
}
