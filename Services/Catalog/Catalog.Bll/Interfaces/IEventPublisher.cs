using Catalog.Bll.IntegrationEvents;

namespace Catalog.Bll.Interfaces;

/// <summary>
/// Publishes integration events through the transactional outbox.
///
/// The implementation adds an outbox record to the current
/// CatalogDbContext. It does not call SaveChangesAsync.
/// The business operation must save the entity and outbox record
/// together using the same scoped DbContext.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync(
        IIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default);
}