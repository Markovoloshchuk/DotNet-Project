using System.ComponentModel.DataAnnotations;

namespace Payments.Api.Models.Requests;

public sealed class ProcessPaymentRequest
{
    [Range(1, long.MaxValue)]
    public long AppointmentId { get; init; }

    [Range(typeof(decimal), "0.01", "999999999999")]
    public decimal Amount { get; init; }

    [Required]
    [StringLength(3, MinimumLength = 3)]
    [RegularExpression(
        "^[A-Za-z]{3}$",
        ErrorMessage = "Currency must be a three-letter ISO currency code.")]
    public string Currency { get; init; } = string.Empty;
}