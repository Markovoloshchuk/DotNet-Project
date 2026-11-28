using System.Diagnostics;
using AutoMapper;
using Catalog.Bll.Caching;
using Catalog.Bll.DTOs.Common;
using Catalog.Bll.DTOs.MedicalServices;
using Catalog.Bll.IntegrationEvents;
using Catalog.Bll.Interfaces;
using Catalog.Dal.UnitOfWork;
using Catalog.Domain.Entities;
using Catalog.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Catalog.Bll.Services;

public sealed class MedicalServiceService : IMedicalServiceService
{
    private static readonly ActivitySource ActivitySource =
        new("Clinic.Catalog");

    private const string CacheKeyPrefix =
        "catalog:medical-service:";

    private readonly IUnitOfWork _unitOfWork;

    private readonly IMapper _mapper;

    private readonly ICatalogCacheService _cache;

    private readonly IEventPublisher _eventPublisher;

    private readonly ILogger<MedicalServiceService> _logger;

    public MedicalServiceService(
        IUnitOfWork unitOfWork,
        IMapper mapper,
        ICatalogCacheService cache,
        IEventPublisher eventPublisher,
        ILogger<MedicalServiceService> logger)
    {
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _cache = cache;
        _eventPublisher = eventPublisher;
        _logger = logger;
    }

    public async Task<IReadOnlyList<MedicalServiceDto>> GetAllAsync(
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.GetAll");

        var services = await _unitOfWork.MedicalServiceQueries
            .GetAllWithDetailsAsync(ct);

        activity?.SetTag("catalog.services.count", services.Count);

        _logger.LogDebug(
            "Retrieved {ServiceCount} medical services",
            services.Count);

        return _mapper.Map<IReadOnlyList<MedicalServiceDto>>(
            services);
    }

    public async Task<MedicalServiceDto> GetByIdAsync(
        long id,
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.GetById");

        activity?.SetTag("catalog.service.id", id);

        if (id <= 0)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        var cacheKey = GetCacheKey(id);

        // Cache-Aside: check L1 and L2 before accessing the database.
        var cachedService = await _cache.GetAsync<MedicalServiceDto>(
            cacheKey,
            ct);

        if (cachedService is not null)
        {
            activity?.SetTag("catalog.cache.hit", true);

            return cachedService;
        }

        activity?.SetTag("catalog.cache.hit", false);

        // Cache MISS: retrieve the entity from the database.
        var service = await _unitOfWork.MedicalServiceQueries
            .GetByIdWithDetailsAsync(id, ct);

        if (service is null)
        {
            activity?.SetStatus(ActivityStatusCode.Error);

            _logger.LogWarning(
                "Medical service {ServiceId} was not found",
                id);

            throw new NotFoundException(
                $"Medical service with ID {id} was not found.");
        }

        var result = _mapper.Map<MedicalServiceDto>(service);

        // Populate L1 and L2 caches.
        await _cache.SetAsync(
            cacheKey,
            result,
            ct);

        _logger.LogDebug(
            "Retrieved medical service {ServiceId} from database",
            id);

        return result;
    }

    public async Task<PagedResultDto<MedicalServiceDto>> SearchAsync(
        SearchMedicalServicesDto filter,
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.Search");

        ArgumentNullException.ThrowIfNull(filter);

        activity?.SetTag(
            "catalog.page.number",
            filter.PageNumber);

        activity?.SetTag(
            "catalog.page.size",
            filter.PageSize);

        var result = await _unitOfWork.MedicalServiceQueries
            .SearchAsync(
                name: filter.Name,
                categoryId: filter.CategoryId,
                minPrice: filter.MinPrice,
                maxPrice: filter.MaxPrice,
                isActive: filter.IsActive,
                pageNumber: filter.PageNumber,
                pageSize: filter.PageSize,
                sortBy: filter.SortBy,
                sortDescending: filter.SortDescending,
                ct: ct);

        activity?.SetTag(
            "catalog.search.result_count",
            result.Items.Count);

        _logger.LogDebug(
            "Medical service search returned {ResultCount} results",
            result.Items.Count);

        return new PagedResultDto<MedicalServiceDto>
        {
            Items = _mapper.Map<IReadOnlyList<MedicalServiceDto>>(
                result.Items),

            PageNumber = result.PageNumber,
            PageSize = result.PageSize,
            TotalCount = result.TotalCount
        };
    }

    public async Task<IReadOnlyList<MedicalServiceDto>>
        GetTopByPriceAsync(
            int count,
            CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.GetTopByPrice");

        activity?.SetTag("catalog.services.requested_count", count);

        var services = await _unitOfWork.MedicalServiceQueries
            .GetTopByPriceAsync(count, ct);

        activity?.SetTag("catalog.services.result_count", services.Count);

        _logger.LogDebug(
            "Retrieved {ResultCount} top-priced medical services",
            services.Count);

        return _mapper.Map<IReadOnlyList<MedicalServiceDto>>(
            services);
    }

    public async Task<MedicalServiceDto> CreateAsync(
        CreateMedicalServiceDto dto,
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.Create");

        ArgumentNullException.ThrowIfNull(dto);

        activity?.SetTag("catalog.category.id", dto.CategoryId);
        activity?.SetTag("catalog.equipment.id", dto.EquipmentId);

        await EnsureReferencesExistAsync(
            dto.CategoryId,
            dto.EquipmentId,
            ct);

        var service = new MedicalService(
            dto.CategoryId,
            dto.ServiceName,
            dto.Price,
            dto.DurationMinutes,
            dto.EquipmentId);

        await _unitOfWork.MedicalServices.AddAsync(service, ct);

        await _unitOfWork.SaveChangesAsync(ct);

        activity?.SetTag("catalog.service.id", service.ServiceId);

        // Invalidate a possible cache entry after successful creation.
        await _cache.RemoveAsync(
            GetCacheKey(service.ServiceId),
            ct);

        var result = await GetByIdAsync(service.ServiceId, ct);

        _logger.LogInformation(
            "Created medical service {ServiceId} in category {CategoryId}",
            service.ServiceId,
            dto.CategoryId);

        return result;
    }

    public async Task<MedicalServiceDto> UpdateAsync(
        long id,
        UpdateMedicalServiceDto dto,
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.Update");

        activity?.SetTag("catalog.service.id", id);

        ArgumentNullException.ThrowIfNull(dto);

        if (id <= 0)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        var service = await _unitOfWork.MedicalServices
            .GetByIdAsync(new object[] { id }, ct);

        if (service is null)
        {
            activity?.SetStatus(ActivityStatusCode.Error);

            _logger.LogWarning(
                "Cannot update medical service {ServiceId}: service was not found",
                id);

            throw new NotFoundException(
                $"Medical service with ID {id} was not found.");
        }

        // Preserve the original values before making changes.
        var originalName = service.ServiceName;
        var originalPrice = service.Price;

        await EnsureReferencesExistAsync(
            dto.CategoryId,
            dto.EquipmentId,
            ct);

        // Apply domain changes.
        service.ChangeCategory(dto.CategoryId);
        service.AssignEquipment(dto.EquipmentId);
        service.Rename(dto.ServiceName);
        service.ChangePrice(dto.Price);
        service.ChangeDuration(dto.DurationMinutes);

        if (dto.IsActive)
        {
            service.Activate();
        }
        else
        {
            service.Deactivate();
        }

        // Obtain the current correlation ID.
        var correlationId = GetCorrelationId();

        // Publish ProductPriceChanged only when the price changed.
        if (service.Price != originalPrice)
        {
            var priceChangedEvent =
                new ProductPriceChangedIntegrationEvent(
                    EventId: Guid.NewGuid(),
                    OccurredAt: DateTimeOffset.UtcNow,
                    CorrelationId: correlationId,
                    ProductId: service.ServiceId,
                    ProductName: service.ServiceName,
                    Price: service.Price);

            await _eventPublisher.PublishAsync(
                priceChangedEvent,
                ct);

            activity?.SetTag(
                "catalog.event.price_changed",
                true);
        }

        // Publish ProductRenamed only when the name changed.
        if (!string.Equals(
                service.ServiceName,
                originalName,
                StringComparison.Ordinal))
        {
            var renamedEvent =
                new ProductRenamedIntegrationEvent(
                    EventId: Guid.NewGuid(),
                    OccurredAt: DateTimeOffset.UtcNow,
                    CorrelationId: correlationId,
                    ProductId: service.ServiceId,
                    ProductName: service.ServiceName,
                    Price: service.Price);

            await _eventPublisher.PublishAsync(
                renamedEvent,
                ct);

            activity?.SetTag(
                "catalog.event.renamed",
                true);
        }

        // One SaveChangesAsync persists BOTH:
        // 1. Updated MedicalService.
        // 2. All corresponding OutboxMessages.
        //
        // Both operations use the same scoped CatalogDbContext
        // and the same EF Core transaction.
        await _unitOfWork.SaveChangesAsync(ct);

        // Invalidate both L1 and L2 after successful database update.
        await _cache.RemoveAsync(
            GetCacheKey(id),
            ct);

        // Reload the updated DTO and populate the cache again.
        var result = await GetByIdAsync(id, ct);

        _logger.LogInformation(
            "Updated medical service {ServiceId}. " +
            "Price changed: {PriceChanged}. " +
            "Name changed: {NameChanged}",
            id,
            service.Price != originalPrice,
            !string.Equals(
                service.ServiceName,
                originalName,
                StringComparison.Ordinal));

        return result;
    }

    public async Task DeleteAsync(
        long id,
        CancellationToken ct = default)
    {
        using var activity = ActivitySource.StartActivity(
            "Catalog.MedicalService.Delete");

        activity?.SetTag("catalog.service.id", id);

        if (id <= 0)
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        var service = await _unitOfWork.MedicalServices
            .GetByIdAsync(new object[] { id }, ct);

        if (service is null)
        {
            activity?.SetStatus(ActivityStatusCode.Error);

            _logger.LogWarning(
                "Cannot delete medical service {ServiceId}: service was not found",
                id);

            throw new NotFoundException(
                $"Medical service with ID {id} was not found.");
        }

        _unitOfWork.MedicalServices.Remove(service);

        await _unitOfWork.SaveChangesAsync(ct);

        // Remove cached data only after successful deletion.
        await _cache.RemoveAsync(
            GetCacheKey(id),
            ct);

        _logger.LogInformation(
            "Deleted medical service {ServiceId}",
            id);
    }

    private static string GetCacheKey(long id)
    {
        return $"{CacheKeyPrefix}{id}";
    }

    private static string GetCorrelationId()
    {
        var activity = Activity.Current;

        var correlationId = activity?
            .GetTagItem("app.correlation_id")?
            .ToString();

        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            return correlationId;
        }

        return activity?.TraceId.ToString()
            ?? Guid.NewGuid().ToString("D");
    }

    private async Task EnsureReferencesExistAsync(
        long categoryId,
        long? equipmentId,
        CancellationToken ct)
    {
        if (categoryId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(categoryId));
        }

        var category = await _unitOfWork.ServiceCategories
            .GetByIdAsync(new object[] { categoryId }, ct);

        if (category is null)
        {
            throw new NotFoundException(
                $"Service category with ID {categoryId} was not found.");
        }

        if (!equipmentId.HasValue)
        {
            return;
        }

        if (equipmentId.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(equipmentId));
        }

        var equipment = await _unitOfWork.Equipment
            .GetByIdAsync(
                new object[] { equipmentId.Value },
                ct);

        if (equipment is null)
        {
            throw new NotFoundException(
                $"Equipment with ID {equipmentId} was not found.");
        }
    }
}