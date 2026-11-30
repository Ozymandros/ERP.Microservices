using AutoMapper;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Audit.Application.Contracts.DTOs;
using MyApp.Audit.Application.Services;
using MyApp.Audit.Application.Tests.Common;
using MyApp.Audit.Domain;
using MyApp.Audit.Domain.Repositories;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Constants;
using MyApp.Shared.Domain.Events;
using MyApp.Shared.Domain.Messaging;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.DTOs;
using MyApp.Shared.Domain.Repositories;
using MyApp.Audit.Domain.Specifications;
using Xunit;

namespace MyApp.Audit.Application.Tests.Services;

/// <summary>Unit tests for <see cref="EntityChangeService"/>.</summary>
public class EntityChangeServiceTests
{
    private readonly Mock<IEntityChangeRepository> _repository = new();
    private readonly Mock<ICacheService> _cache = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IEventPublisher> _eventPublisher = new();
    private readonly Mock<ILogger<EntityChangeService>> _logger = new();
    private readonly IMapper _mapper;
    private readonly EntityChangeService _sut;

    /// <summary>Initializes mocks and constructs the system under test.</summary>
    public EntityChangeServiceTests()
    {
        _mapper = MapperTestHelper.CreateMapper();
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());
        _sut = new EntityChangeService(_repository.Object, _mapper, _cache.Object, _unitOfWork.Object, _eventPublisher.Object, _logger.Object);
    }

    [Fact]
    public async Task GetByIdAsync_CacheHit_ReturnsCachedWithoutRepositoryCall()
    {
        var id = Guid.NewGuid();
        var cached = new EntityChangeDto(
            id, "Product", Guid.NewGuid(), "Created", null, null,
            DateTime.UtcNow, "user", null, null, []);

        _cache.Setup(c => c.GetStateAsync<EntityChangeDto>($"audit:entity-change:{id}"))
            .ReturnsAsync(cached);

        var result = await _sut.GetByIdAsync(id);

        result.Should().BeSameAs(cached);
        _repository.Verify(r => r.GetByIdWithPropertiesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_CacheMiss_LoadsFromRepositoryAndCaches()
    {
        var id = Guid.NewGuid();
        var entity = new EntityChange(id)
        {
            EntityName = "Product",
            EntityId = Guid.NewGuid(),
            ChangeType = ChangeTypeEnum.Created,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };

        _cache.Setup(c => c.GetStateAsync<EntityChangeDto>($"audit:entity-change:{id}"))
            .ReturnsAsync((EntityChangeDto?)null);
        _repository.Setup(r => r.GetByIdWithPropertiesAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(entity);

        var result = await _sut.GetByIdAsync(id);

        result.Should().NotBeNull();
        result!.ChangeType.Should().Be("Created");
        _cache.Verify(c => c.SaveStateAsync(
            $"audit:entity-change:{id}",
            It.IsAny<EntityChangeDto>(),
            It.IsAny<TimeSpan?>()), Times.Once);
    }

    [Fact]
    public async Task RecordAsync_PersistsAndInvalidatesEntityCache()
    {
        var entityId = Guid.NewGuid();
        var dto = new CreateEntityChangeDto
        {
            EntityName = "Order",
            EntityId = entityId,
            ChangeType = ChangeTypeEnum.Updated,
            PropertyChanges =
            [
                new CreatePropertyChangeDto { PropertyName = "Status", OriginalValue = "Draft", NewValue = "Submitted" }
            ]
        };

        EntityChange? saved = null;
        _repository.Setup(r => r.AddAsync(It.IsAny<EntityChange>()))
            .Callback<EntityChange>(e => saved = e)
            .ReturnsAsync((EntityChange e) => e);
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());
        _repository.Setup(r => r.GetByIdWithPropertiesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => saved);

        var result = await _sut.RecordAsync(dto);

        result.EntityName.Should().Be("Order");
        result.PropertyChanges.Should().HaveCount(1);
        _cache.Verify(c => c.RemoveStateAsync($"audit:entity:Order:{entityId}"), Times.Once);
    }

    [Fact]
    public async Task QueryAsync_ReturnsMappedPaginatedResult()
    {
        var entity = new EntityChange(Guid.NewGuid())
        {
            EntityName = "Product",
            EntityId = Guid.NewGuid(),
            ChangeType = ChangeTypeEnum.Deleted,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };

        var page = new PaginatedResult<EntityChange>(
            [entity], 1, 10, 1);

        _repository.Setup(r => r.QueryAsync(
                It.IsAny<MyApp.Shared.Domain.Specifications.ISpecification<EntityChange>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var spec = new EntityChangeQuerySpec(new QuerySpec { Page = 1, PageSize = 10 });
        var result = await _sut.QueryAsync(spec);

        result.Items.Should().HaveCount(1);
        result.Items.First().ChangeType.Should().Be("Deleted");
    }

    [Fact]
    public async Task QueryAsync_PassesCancellationTokenToRepository()
    {
        var cts = new CancellationTokenSource();
        var page = new PaginatedResult<EntityChange>([], 1, 10, 0);
        _repository.Setup(r => r.QueryAsync(
                It.IsAny<MyApp.Shared.Domain.Specifications.ISpecification<EntityChange>>(),
                cts.Token))
            .ReturnsAsync(page);

        var spec = new EntityChangeQuerySpec(new QuerySpec { Page = 1, PageSize = 10 });
        await _sut.QueryAsync(spec, cts.Token);

        _repository.Verify(r => r.QueryAsync(
            It.IsAny<MyApp.Shared.Domain.Specifications.ISpecification<EntityChange>>(),
            cts.Token), Times.Once);
    }

    [Fact]
    public async Task RecordFromEventAsync_PersistsEachMappedChange()
    {
        var entityId = Guid.NewGuid();
        var evt = new EntityChangesSavedEvent(
            ServiceNames.Billing,
            [
                new EntityChangePayload(
                    "Invoice",
                    entityId,
                    "Modified",
                    [new PropertyChangePayload("Status", "Draft", "Issued")],
                    """{"Status":"Draft"}""",
                    """{"Status":"Issued"}""")
            ]);

        _repository.Setup(r => r.AddAsync(It.IsAny<EntityChange>())).ReturnsAsync((EntityChange e) => e);
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());
        _repository.Setup(r => r.GetByIdWithPropertiesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => new EntityChange(id)
            {
                EntityName = "Invoice",
                EntityId = entityId,
                ChangeType = ChangeTypeEnum.Updated,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = "system"
            });

        await _sut.RecordFromEventAsync(evt);

        _repository.Verify(r => r.AddAsync(It.IsAny<EntityChange>()), Times.Once);
        _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetByEntityAsync_CacheHit_SkipsRepository()
    {
        var entityId = Guid.NewGuid();
        var cached = new List<EntityChangeDto>
        {
            new(Guid.NewGuid(), "Product", entityId, "Updated", null, null,
                DateTime.UtcNow, "user", null, null, [])
        };
        _cache.Setup(c => c.GetStateAsync<List<EntityChangeDto>>($"audit:entity:Product:{entityId}"))
            .ReturnsAsync(cached);

        var result = await _sut.GetByEntityAsync("Product", entityId);

        result.Should().BeSameAs(cached);
        _repository.Verify(r => r.GetByEntityAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByEntityAsync_UpdatedWithSnapshots_DerivesPropertyChanges()
    {
        var entityId = Guid.NewGuid();
        var change = new EntityChange(Guid.NewGuid())
        {
            EntityName = "Product",
            EntityId = entityId,
            ChangeType = ChangeTypeEnum.Updated,
            OriginalValue = """{"Name":"Alpha"}""",
            NewValue = """{"Name":"Beta"}""",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };

        _cache.Setup(c => c.GetStateAsync<List<EntityChangeDto>>(It.IsAny<string>()))
            .ReturnsAsync((List<EntityChangeDto>?)null);
        _repository.Setup(r => r.GetByEntityAsync("Product", entityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EntityChange> { change });
        _cache.Setup(c => c.SaveStateAsync(It.IsAny<string>(), It.IsAny<List<EntityChangeDto>>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.GetByEntityAsync("Product", entityId);

        result.Should().ContainSingle();
        result[0].PropertyChanges.Should().ContainSingle(p =>
            p.PropertyName == "Name" && p.OriginalValue == "Alpha" && p.NewValue == "Beta");
    }

    [Fact]
    public async Task RecordAsync_DoesNotPublishAuditTopic()
    {
        var dto = new CreateEntityChangeDto
        {
            EntityName = "Order",
            EntityId = Guid.NewGuid(),
            ChangeType = ChangeTypeEnum.Created
        };

        _repository.Setup(r => r.AddAsync(It.IsAny<EntityChange>())).ReturnsAsync((EntityChange e) => e);
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());
        _repository.Setup(r => r.GetByIdWithPropertiesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => new EntityChange(id)
            {
                EntityName = "Order",
                EntityId = dto.EntityId,
                ChangeType = ChangeTypeEnum.Created,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = "system"
            });

        await _sut.RecordAsync(dto);

        _eventPublisher.Verify(
            e => e.PublishAsync(
                MessagingConstants.Topics.AuditEntityChangesSaved,
                It.IsAny<EntityChangesSavedEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_NotFound_ReturnsNull()
    {
        var id = Guid.NewGuid();
        _cache.Setup(c => c.GetStateAsync<EntityChangeDto>($"audit:entity-change:{id}"))
            .ReturnsAsync((EntityChangeDto?)null);
        _repository.Setup(r => r.GetByIdWithPropertiesAsync(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((EntityChange?)null);

        var result = await _sut.GetByIdAsync(id);

        result.Should().BeNull();
    }

    [Fact]
    public async Task RecordFromEventAsync_SkipsUnmappedPayloadStates()
    {
        var evt = new EntityChangesSavedEvent(
            ServiceNames.Billing,
            [
                new EntityChangePayload(
                    "Invoice",
                    Guid.NewGuid(),
                    "Detached",
                    [],
                    null,
                    null)
            ]);

        await _sut.RecordFromEventAsync(evt);

        _repository.Verify(r => r.AddAsync(It.IsAny<EntityChange>()), Times.Never);
    }

    [Fact]
    public async Task GetByEntityAsync_CreatedChange_DoesNotDerivePropertyChanges()
    {
        var entityId = Guid.NewGuid();
        var change = new EntityChange(Guid.NewGuid())
        {
            EntityName = "Product",
            EntityId = entityId,
            ChangeType = ChangeTypeEnum.Created,
            OriginalValue = null,
            NewValue = """{"Name":"Alpha"}""",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };

        _cache.Setup(c => c.GetStateAsync<List<EntityChangeDto>>(It.IsAny<string>()))
            .ReturnsAsync((List<EntityChangeDto>?)null);
        _repository.Setup(r => r.GetByEntityAsync("Product", entityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EntityChange> { change });
        _cache.Setup(c => c.SaveStateAsync(It.IsAny<string>(), It.IsAny<List<EntityChangeDto>>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.GetByEntityAsync("Product", entityId);

        result.Should().ContainSingle();
        result[0].PropertyChanges.Should().BeEmpty();
    }

    [Fact]
    public async Task GetByEntityAsync_UpdatedWithExistingPropertyChanges_KeepsThem()
    {
        var entityId = Guid.NewGuid();
        var change = new EntityChange(Guid.NewGuid())
        {
            EntityName = "Product",
            EntityId = entityId,
            ChangeType = ChangeTypeEnum.Updated,
            OriginalValue = """{"Name":"Alpha"}""",
            NewValue = """{"Name":"Beta"}""",
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };
        change.PropertyChanges.Add(new PropertyChange(Guid.NewGuid())
        {
            EntityChangeId = change.Id,
            PropertyName = "Status",
            OriginalValue = "A",
            NewValue = "B"
        });

        _cache.Setup(c => c.GetStateAsync<List<EntityChangeDto>>(It.IsAny<string>()))
            .ReturnsAsync((List<EntityChangeDto>?)null);
        _repository.Setup(r => r.GetByEntityAsync("Product", entityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EntityChange> { change });
        _cache.Setup(c => c.SaveStateAsync(It.IsAny<string>(), It.IsAny<List<EntityChangeDto>>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.GetByEntityAsync("Product", entityId);

        result.Should().ContainSingle();
        result[0].PropertyChanges.Should().ContainSingle(p => p.PropertyName == "Status");
    }

    [Fact]
    public async Task GetByEntityAsync_UpdatedWithEmptySnapshots_DoesNotDerive()
    {
        var entityId = Guid.NewGuid();
        var change = new EntityChange(Guid.NewGuid())
        {
            EntityName = "Product",
            EntityId = entityId,
            ChangeType = ChangeTypeEnum.Updated,
            OriginalValue = " ",
            NewValue = null,
            CreatedAt = DateTime.UtcNow,
            CreatedBy = "user"
        };

        _cache.Setup(c => c.GetStateAsync<List<EntityChangeDto>>(It.IsAny<string>()))
            .ReturnsAsync((List<EntityChangeDto>?)null);
        _repository.Setup(r => r.GetByEntityAsync("Product", entityId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<EntityChange> { change });
        _cache.Setup(c => c.SaveStateAsync(It.IsAny<string>(), It.IsAny<List<EntityChangeDto>>(), It.IsAny<TimeSpan?>()))
            .Returns(Task.CompletedTask);

        var result = await _sut.GetByEntityAsync("Product", entityId);

        result.Should().ContainSingle();
        result[0].PropertyChanges.Should().BeEmpty();
    }
}
