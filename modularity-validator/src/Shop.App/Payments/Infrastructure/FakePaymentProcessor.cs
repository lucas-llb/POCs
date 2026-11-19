using Shop.Payments.Application;

namespace Shop.Payments.Infrastructure;

public sealed class FakePaymentProcessor : IPaymentProcessor
{
    private const decimal ApprovalLimit = 10_000m;

    public Task<PaymentProcessingResult> ProcessAsync(
        Guid paymentId,
        decimal amount,
        CancellationToken cancellationToken = default)
    {
        var approved = amount < ApprovalLimit;

        return Task.FromResult(
            approved
                ? new PaymentProcessingResult(true, $"txn_{paymentId:N}", null)
                : new PaymentProcessingResult(
                    false,
                    null,
                    "Amount exceeds the demo approval limit."));
    }
}
