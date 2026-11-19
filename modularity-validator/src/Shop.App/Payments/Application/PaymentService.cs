using Shop.Contracts;
using Shop.Payments.Domain;

namespace Shop.Payments.Application;

public sealed class PaymentService(IPaymentProcessor processor, IPaymentLedger ledger)
    : IPaymentGateway
{
    public async Task<PaymentResult> ChargeAsync(
        PaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var payment = Payment.Create(request.OrderId, request.Amount);
        var processing = await processor.ProcessAsync(
            payment.Id,
            payment.Amount,
            cancellationToken);

        payment.Complete(processing.Approved, processing.TransactionId);
        await ledger.RecordAsync(payment, cancellationToken);

        return new PaymentResult(
            processing.Approved,
            processing.TransactionId,
            processing.FailureReason);
    }
}
