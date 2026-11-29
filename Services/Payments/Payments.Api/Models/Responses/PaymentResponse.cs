namespace Payments.Api.Models.Responses;

public sealed record PaymentResponse(
    Guid Id,
    string UserId,
    long AppointmentId,
    decimal Amount,
    string Currency,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? RefundedAtUtc);