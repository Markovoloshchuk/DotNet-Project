using Payments.Api.Domain;
using Payments.Api.Models.Requests;
using Payments.Api.Models.Responses;
using Payments.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Authorization;

namespace Payments.Api.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize]
public sealed class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;

    public PaymentsController(IPaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    // GET /api/payments
    [HttpGet]
    [RequirePermission(PermissionPolicies.PaymentsRead)]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PaymentResponse>),
        StatusCodes.Status200OK)]
    public IActionResult GetAll()
    {
        var payments = _paymentService.GetAll()
            .Select(MapPayment)
            .ToArray();

        return Ok(payments);
    }

    // GET /api/payments/{id}
    [HttpGet("{id:guid}")]
    [RequirePermission(PermissionPolicies.PaymentsRead)]
    [ProducesResponseType(
        typeof(PaymentResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetById(Guid id)
    {
        var payment = _paymentService.GetById(id);

        if (payment is null)
        {
            return NotFound(new
            {
                message = "Payment was not found."
            });
        }

        return Ok(MapPayment(payment));
    }

    // POST /api/payments/process
    [HttpPost("process")]
    [RequirePermission(PermissionPolicies.PaymentsProcess)]
    [ProducesResponseType(
        typeof(PaymentResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Process(
        [FromBody] ProcessPaymentRequest request)
    {
        var userId =
            User.FindFirst("userId")?.Value ??
            User.FindFirst("sub")?.Value;

        if (string.IsNullOrWhiteSpace(userId))
        {
            return Unauthorized();
        }

        var payment = _paymentService.Process(
            userId,
            request.AppointmentId,
            request.Amount,
            request.Currency);

        var response = MapPayment(payment);

        return CreatedAtAction(
            nameof(GetById),
            new { id = payment.Id },
            response);
    }

    // POST /api/payments/{id}/refund
    [HttpPost("{id:guid}/refund")]
    [RequirePermission(PermissionPolicies.PaymentsRefund)]
    [ProducesResponseType(
        typeof(PaymentResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public IActionResult Refund(Guid id)
    {
        try
        {
            var payment = _paymentService.Refund(id);

            if (payment is null)
            {
                return NotFound(new
                {
                    message = "Payment was not found."
                });
            }

            return Ok(MapPayment(payment));
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new
            {
                message = exception.Message
            });
        }
    }

    private static PaymentResponse MapPayment(Payment payment)
    {
        return new PaymentResponse(
            payment.Id,
            payment.UserId,
            payment.AppointmentId,
            payment.Amount,
            payment.Currency,
            payment.Status.ToString(),
            payment.CreatedAtUtc,
            payment.RefundedAtUtc);
    }
}