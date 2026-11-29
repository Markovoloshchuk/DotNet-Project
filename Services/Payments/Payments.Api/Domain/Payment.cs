namespace Payments.Api.Domain;

public enum PaymentStatus
{
    Processed = 1,
    Refunded = 2
}

public sealed record Payment(
    Guid Id,
    string UserId,
    long AppointmentId,
    decimal Amount,
    string Currency,
    PaymentStatus Status,
    DateTime CreatedAtUtc,
    DateTime? RefundedAtUtc);