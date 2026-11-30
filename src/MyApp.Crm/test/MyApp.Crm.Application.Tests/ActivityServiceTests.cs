using AutoMapper;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Crm.Application.Contracts.DTOs;
using MyApp.Crm.Application.Services;
using MyApp.Crm.Domain.Activities;
using MyApp.Shared.Domain.DTOs;
using MyApp.Shared.Domain.Events;
using MyApp.Shared.Domain.Messaging;
using MyApp.Shared.Domain.Repositories;

namespace MyApp.Crm.Application.Tests;

public class ActivityServiceTests
{
    private readonly Mock<IActivityRepository> _repo = new();
    private readonly Mock<IMapper> _mapper = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly Mock<IEventPublisher> _events = new();
    private readonly ActivityService _sut;

    public ActivityServiceTests()
    {
        _uow.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());
        _events.Setup(e => e.PublishAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _sut = new ActivityService(
            _repo.Object,
            _mapper.Object,
            Mock.Of<ILogger<ActivityService>>(),
            _uow.Object,
            _events.Object);
    }

    [Fact]
    public async Task GetByIdAsync_Existing_ReturnsMappedDto()
    {
        var id = Guid.NewGuid();
        var activity = new Activity(id, "Call", ActivityType.Call, DateTimeOffset.UtcNow.AddDays(1), "agent", customerId: Guid.NewGuid());
        var dto = new ActivityDto(
            id, "Call", "Call", "Open", activity.DueAt, null, "agent",
            null, null, activity.CustomerId, activity.CreatedAt, activity.UpdatedAt);

        _repo.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(activity);
        _mapper.Setup(m => m.Map<ActivityDto>(activity)).Returns(dto);

        var result = await _sut.GetByIdAsync(id);

        Assert.NotNull(result);
        Assert.Equal("Call", result!.Subject);
    }

    [Fact]
    public async Task CompleteAsync_Existing_CompletesActivity()
    {
        var id = Guid.NewGuid();
        var activity = new Activity(id, "Call", ActivityType.Call, DateTimeOffset.UtcNow.AddDays(1), "agent", customerId: Guid.NewGuid());
        _repo.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(activity);
        _repo.Setup(r => r.UpdateAsync(activity)).ReturnsAsync(activity);
        _mapper.Setup(m => m.Map<ActivityDto>(activity))
            .Returns((Activity a) => new ActivityDto(
                a.Id, a.Subject, a.Type.ToString(), a.Status.ToString(), a.DueAt, a.CompletedAt,
                a.AssignedToUsername, a.LeadId, a.OpportunityId, a.CustomerId, a.CreatedAt, a.UpdatedAt));

        var result = await _sut.CompleteAsync(id, new CompleteActivityDto("done"));

        Assert.Equal(ActivityStatus.Completed.ToString(), result.Status);
        Assert.NotNull(result.CompletedAt);
    }

    [Fact]
    public async Task CreateAsync_Valid_AddsActivityAndPublishes()
    {
        _repo.Setup(r => r.AddAsync(It.IsAny<Activity>())).ReturnsAsync((Activity a) => a);
        _mapper.Setup(m => m.Map<ActivityDto>(It.IsAny<Activity>()))
            .Returns((Activity a) => new ActivityDto(
                a.Id, a.Subject, a.Type.ToString(), a.Status.ToString(), a.DueAt, a.CompletedAt,
                a.AssignedToUsername, a.LeadId, a.OpportunityId, a.CustomerId, a.CreatedAt, a.UpdatedAt));

        var dueAt = DateTimeOffset.UtcNow.AddDays(2);
        var result = await _sut.CreateAsync(new CreateActivityDto(
            "Follow up", "Call", dueAt, "agent", null, null, Guid.NewGuid()));

        Assert.Equal("Follow up", result.Subject);
        Assert.Equal(ActivityType.Call.ToString(), result.Type);
        _repo.Verify(r => r.AddAsync(It.Is<Activity>(a => a.Subject == "Follow up")), Times.Once);
        _events.Verify(e => e.PublishAsync(
            It.IsAny<string>(),
            It.IsAny<CrmActivityCreatedEvent>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_InvalidType_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _sut.CreateAsync(new CreateActivityDto(
                "X", "NotAType", DateTimeOffset.UtcNow, "agent", null, null, null)));
    }

    [Fact]
    public async Task GetByIdAsync_Missing_ReturnsNull()
    {
        var id = Guid.NewGuid();
        _repo.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((Activity?)null);

        var result = await _sut.GetByIdAsync(id);

        Assert.Null(result);
    }

    [Fact]
    public async Task ListAsync_ReturnsMappedDtos()
    {
        var activity = new Activity(Guid.NewGuid(), "Call", ActivityType.Call, DateTimeOffset.UtcNow.AddDays(1), "agent", customerId: Guid.NewGuid());
        var dto = new ActivityDto(
            activity.Id, activity.Subject, "Call", "Open", activity.DueAt, null, "agent",
            null, null, activity.CustomerId, activity.CreatedAt, activity.UpdatedAt);
        _repo.Setup(r => r.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<Activity> { activity });
        _mapper.Setup(m => m.Map<IEnumerable<ActivityDto>>(It.IsAny<IEnumerable<Activity>>()))
            .Returns(new List<ActivityDto> { dto });

        var result = (await _sut.ListAsync()).ToList();

        Assert.Single(result);
        Assert.Equal(activity.Id, result[0].Id);
    }

    [Fact]
    public async Task QueryAsync_ReturnsPaginatedResult()
    {
        var activity = new Activity(Guid.NewGuid(), "Email", ActivityType.Email, DateTimeOffset.UtcNow, "agent", leadId: Guid.NewGuid());
        var dto = new ActivityDto(
            activity.Id, activity.Subject, "Email", "Open", activity.DueAt, null, "agent",
            activity.LeadId, null, null, activity.CreatedAt, activity.UpdatedAt);
        var page = new MyApp.Shared.Domain.Pagination.PaginatedResult<Activity>([activity], 1, 10, 1);
        _repo.Setup(r => r.QueryAsync(It.IsAny<MyApp.Shared.Domain.Specifications.ISpecification<Activity>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        _mapper.Setup(m => m.Map<ActivityDto>(activity)).Returns(dto);

        var result = await _sut.QueryAsync(new ActivityQuerySpec(new MyApp.Shared.Domain.Pagination.QuerySpec()));

        Assert.Single(result.Items);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task CompleteAsync_NotFound_Throws()
    {
        var id = Guid.NewGuid();
        _repo.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((Activity?)null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.CompleteAsync(id, new CompleteActivityDto("done")));
    }
}
