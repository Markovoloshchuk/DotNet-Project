using Payments.Api.Domain;

namespace Payments.Api.Services;

public interface IPaymentService
{
    IReadOnlyCollection<Payment> GetAll();

    Payment? GetById(Guid id);

    Payment Process(
        string userId,
        long appointmentId,
        decimal amount,
        string currency);

    Payment? Refund(Guid id);
}