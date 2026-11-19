namespace Shop.Payments.Domain;

public interface IPaymentLedger
{
    Task RecordAsync(Payment payment, CancellationToken cancellationToken = default);
}
