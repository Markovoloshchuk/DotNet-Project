using System.Collections.Concurrent;
using Payments.Api.Domain;

namespace Payments.Api.Services;

public sealed class InMemoryPaymentService : IPaymentService
{
    private readonly ConcurrentDictionary<Guid, Payment> _payments =
        new();

    private readonly TimeProvider _timeProvider;

    public InMemoryPaymentService(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public IReadOnlyCollection<Payment> GetAll()
    {
        return _payments.Values
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ToArray();
    }

    public Payment? GetById(Guid id)
    {
        return _payments.TryGetValue(id, out var payment)
            ? payment
            : null;
    }

    public Payment Process(
        string userId,
        long appointmentId,
        decimal amount,
        string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);

        if (appointmentId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(appointmentId));
        }

        if (amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        var payment = new Payment(
            Id: Guid.NewGuid(),
            UserId: userId,
            AppointmentId: appointmentId,
            Amount: amount,
            Currency: currency.ToUpperInvariant(),
            Status: PaymentStatus.Processed,
            CreatedAtUtc: _timeProvider.GetUtcNow().UtcDateTime,
            RefundedAtUtc: null);

        if (!_payments.TryAdd(payment.Id, payment))
        {
            throw new InvalidOperationException(
                "Unable to create payment.");
        }

        return payment;
    }

    public Payment? Refund(Guid id)
    {
        while (true)
        {
            if (!_payments.TryGetValue(id, out var payment))
            {
                return null;
            }

            if (payment.Status != PaymentStatus.Processed)
            {
                throw new InvalidOperationException(
                    "Only processed payments can be refunded.");
            }

            var refundedPayment = payment with
            {
                Status = PaymentStatus.Refunded,
                RefundedAtUtc =
                    _timeProvider.GetUtcNow().UtcDateTime
            };

            // Compare-and-swap prevents concurrent duplicate refunds.
            if (_payments.TryUpdate(
                    id,
                    refundedPayment,
                    payment))
            {
                return refundedPayment;
            }
        }
    }
}