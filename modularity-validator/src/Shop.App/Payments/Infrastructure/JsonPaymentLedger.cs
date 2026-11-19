using System.Text.Json;
using Shop.Payments.Domain;

namespace Shop.Payments.Infrastructure;

public sealed class JsonPaymentLedger : IPaymentLedger
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    public JsonPaymentLedger(string path)
    {
        _path = path;
    }

    public async Task RecordAsync(
        Payment payment,
        CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            var records = Load();
            records.Add(
                new PaymentRecord(
                    payment.Id,
                    payment.OrderId,
                    payment.Amount,
                    payment.Status.ToString(),
                    payment.TransactionId));

            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(
                _path,
                JsonSerializer.Serialize(records, JsonOptions),
                cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private List<PaymentRecord> Load()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<PaymentRecord>>(File.ReadAllText(_path)) ?? [];
    }

    private sealed record PaymentRecord(
        Guid Id,
        Guid OrderId,
        decimal Amount,
        string Status,
        string? TransactionId);
}
