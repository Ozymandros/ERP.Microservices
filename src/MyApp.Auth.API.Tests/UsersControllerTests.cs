using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Auth.API.Controllers;
using MyApp.Auth.Application.Contracts.DTOs;
using MyApp.Auth.Application.Contracts.Services;
using MyApp.Auth.Domain.Entities;
using MyApp.Shared.Domain.Caching;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Security;
using MyApp.Shared.Domain.Specifications;
using Xunit;

namespace MyApp.Auth.API.Tests;

public class UsersControllerTests
{
    private readonly Mock<IUserService> _userService = new();
    private readonly Mock<ICacheService> _cacheService = new();
    private readonly Mock<ILogSanitizer> _logSanitizer = new();
    private readonly Mock<ILogger<UsersController>> _logger = new();
    private readonly UsersController _sut;

    public UsersControllerTests()
    {
        _sut = new UsersController(_userService.Object, _logger.Object, _cacheService.Object, _logSanitizer.Object);
        _sut.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
    }

    [Fact]
    public async Task ExportToXlsx_ReturnsFile()
    {
        var users = new List<UserDto> { new(Guid.NewGuid()) { Email = "a@test.com", Username = "usera" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<UserDto>>("all_users")).ReturnsAsync(users);

        var result = await _sut.ExportToXlsx(CancellationToken.None);

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task ExportToPdf_ReturnsFile()
    {
        var users = new List<UserDto> { new(Guid.NewGuid()) { Email = "a@test.com", Username = "usera" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<UserDto>>("all_users")).ReturnsAsync(users);

        var result = await _sut.ExportToPdf(CancellationToken.None);

        result.Should().BeOfType<FileContentResult>();
    }

    [Fact]
    public async Task GetAll_CacheHit_ReturnsCachedUsers()
    {
        var cached = new List<UserDto> { new(Guid.NewGuid()) { Email = "a@test.com", Username = "usera" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<UserDto>>("all_users")).ReturnsAsync(cached);

        var result = await _sut.GetAll(new QuerySpec(), CancellationToken.None);

        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeSameAs(cached);
        _userService.Verify(s => s.GetAllUsersAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAll_CacheMiss_CallsService()
    {
        var users = new List<UserDto> { new(Guid.NewGuid()) { Username = "u1" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<UserDto>>("all_users"))
            .ReturnsAsync((IEnumerable<UserDto>?)null);
        _userService.Setup(s => s.GetAllUsersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(users);

        var result = await _sut.GetAll(new QuerySpec(), CancellationToken.None);

        result.Should().BeOfType<OkObjectResult>();
        _userService.Verify(s => s.GetAllUsersAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetById_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _cacheService.Setup(c => c.GetStateAsync<UserDto>($"User-{id}")).ReturnsAsync((UserDto?)null);
        _userService.Setup(s => s.GetUserByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync((UserDto?)null);

        var result = await _sut.GetById(id, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundResult>();
    }

    [Fact]
    public async Task GetById_Exists_ReturnsUser()
    {
        var id = Guid.NewGuid();
        var user = new UserDto(id) { Username = "found" };
        _cacheService.Setup(c => c.GetStateAsync<UserDto>($"User-{id}")).ReturnsAsync((UserDto?)null);
        _userService.Setup(s => s.GetUserByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _cacheService.Setup(c => c.SaveStateAsync(It.IsAny<string>(), user, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetById(id, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().Be(user);
    }

    [Fact]
    public async Task GetAllPaginated_ReturnsOk()
    {
        var page = new PaginatedResult<UserDto>(
            new[] { new UserDto(Guid.NewGuid()) { Username = "paged" } },
            1, 10, 1);
        _userService
            .Setup(s => s.GetAllUsersPaginatedAsync(1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.GetAllPaginated(1, 10, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().Be(page);
    }

    [Fact]
    public async Task Search_WithValidQuery_ReturnsOk()
    {
        var page = new PaginatedResult<UserDto>(
            new[] { new UserDto(Guid.NewGuid()) { Username = "search" } },
            1, 10, 1);
        _userService
            .Setup(s => s.QueryUsersAsync(It.IsAny<ISpecification<ApplicationUser>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _sut.Search(new QuerySpec(), CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().Be(page);
    }

    [Fact]
    public async Task Search_WithInvalidQuery_ReturnsBadRequest()
    {
        _userService
            .Setup(s => s.QueryUsersAsync(It.IsAny<ISpecification<ApplicationUser>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ArgumentException("Invalid filter"));

        var result = await _sut.Search(new QuerySpec(), CancellationToken.None);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task CreateUser_WithValidDto_ReturnsCreated()
    {
        var createDto = new CreateUserDto(Guid.NewGuid())
        {
            Email = "new@test.com",
            Username = "newuser01",
            Password = "Password1!"
        };
        var created = new UserDto(createDto.Id) { Username = createDto.Username, Email = createDto.Email };
        _userService.Setup(s => s.CreateUserAsync(createDto)).ReturnsAsync(created);

        var result = await _sut.CreateUser(createDto);

        var createdResult = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        createdResult.Value.Should().Be(created);
    }

    [Fact]
    public async Task CreateUser_WhenServiceReturnsNull_ReturnsBadRequest()
    {
        var createDto = new CreateUserDto(Guid.NewGuid())
        {
            Email = "fail@test.com",
            Username = "failuser1",
            Password = "Password1!"
        };
        _userService.Setup(s => s.CreateUserAsync(createDto)).ReturnsAsync((UserDto?)null);

        var result = await _sut.CreateUser(createDto);

        result.Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task GetCurrentUser_Found_ReturnsOk()
    {
        var user = new UserDto(Guid.NewGuid()) { Username = "me" };
        _userService.Setup(s => s.GetCurrentUserAsync(It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await _sut.GetCurrentUser(CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(user);
    }

    [Fact]
    public async Task GetCurrentUser_NotFound_Returns404()
    {
        _userService.Setup(s => s.GetCurrentUserAsync(It.IsAny<CancellationToken>())).ReturnsAsync((UserDto?)null);

        var result = await _sut.GetCurrentUser(CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task GetByEmail_Found_ReturnsOk()
    {
        var user = new UserDto(Guid.NewGuid()) { Email = "a@test.com" };
        _userService.Setup(s => s.GetUserByEmailAsync("a@test.com", It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await _sut.GetByEmail("a@test.com", CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(user);
    }

    [Fact]
    public async Task GetByEmail_NotFound_Returns404()
    {
        _userService.Setup(s => s.GetUserByEmailAsync("missing@test.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserDto?)null);

        var result = await _sut.GetByEmail("missing@test.com", CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Update_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateUserDto(FirstName: "A", LastName: "B");
        _userService.Setup(s => s.UpdateUserAsync(id, dto)).ReturnsAsync(true);
        _cacheService.Setup(c => c.RemoveStateAsync($"User-{id}")).Returns(Task.CompletedTask);

        var result = await _sut.Update(id, dto);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Update_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        var dto = new UpdateUserDto(FirstName: "A");
        _userService.Setup(s => s.UpdateUserAsync(id, dto)).ReturnsAsync(false);

        var result = await _sut.Update(id, dto);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _userService.Setup(s => s.DeleteUserAsync(id)).ReturnsAsync(true);
        _cacheService.Setup(c => c.RemoveStateAsync(It.IsAny<string>())).Returns(Task.CompletedTask);

        var result = await _sut.Delete(id);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _userService.Setup(s => s.DeleteUserAsync(id)).ReturnsAsync(false);

        var result = await _sut.Delete(id);

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task AssignRole_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _userService.Setup(s => s.AssignRoleAsync(id, "Admin")).ReturnsAsync(true);
        _cacheService.Setup(c => c.RemoveStateAsync($"User-{id}")).Returns(Task.CompletedTask);

        var result = await _sut.AssignRole(id, "Admin");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task AssignRole_NotFound_Returns404()
    {
        var id = Guid.NewGuid();
        _userService.Setup(s => s.AssignRoleAsync(id, "Missing")).ReturnsAsync(false);

        var result = await _sut.AssignRole(id, "Missing");

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task RemoveRole_Success_ReturnsNoContent()
    {
        var id = Guid.NewGuid();
        _userService.Setup(s => s.RemoveRoleAsync(id, "Admin")).ReturnsAsync(true);
        _cacheService.Setup(c => c.RemoveStateAsync($"User-{id}")).Returns(Task.CompletedTask);

        var result = await _sut.RemoveRole(id, "Admin");

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task GetRoles_CacheMiss_ReturnsRoles()
    {
        var id = Guid.NewGuid();
        var roles = new List<RoleDto> { new(Guid.NewGuid()) { Name = "Admin" } };
        _cacheService.Setup(c => c.GetStateAsync<IEnumerable<RoleDto>>($"Roles-{id}"))
            .ReturnsAsync((IEnumerable<RoleDto>?)null);
        _userService.Setup(s => s.GetUserRolesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(roles);
        _cacheService.Setup(c => c.SaveStateAsync($"Roles-{id}", roles, It.IsAny<TimeSpan?>())).Returns(Task.CompletedTask);

        var result = await _sut.GetRoles(id, CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeSameAs(roles);
    }
}