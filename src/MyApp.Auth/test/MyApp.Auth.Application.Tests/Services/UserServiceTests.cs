using AutoMapper;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Auth.Application.Contracts.DTOs;
using MyApp.Auth.Application.Services;
using MyApp.Auth.Application.Tests.Builders;
using MyApp.Auth.Application.Tests.Common;
using MyApp.Auth.Domain.Entities;
using MyApp.Auth.Domain.Repositories;
using MyApp.Auth.Domain.Specifications;
using MyApp.Shared.Domain.DTOs;
using MyApp.Shared.Domain.Messaging;
using MyApp.Shared.Domain.Pagination;
using MyApp.Shared.Domain.Repositories;
using MyApp.Shared.Domain.Security;
using MyApp.Shared.Domain.Specifications;
using System.Security.Claims;
using Xunit;

namespace MyApp.Auth.Application.Tests.Services;

/// <summary>
/// Unit tests for User Service.
/// </summary>
public class UserServiceTests : BaseServiceTest
{
    private readonly Mock<IUserRepository> _mockUserRepository;
    private readonly Mock<IRoleRepository> _mockRoleRepository;
    private readonly Mock<UserManager<ApplicationUser>> _mockUserManager;
    private readonly Mock<RoleManager<ApplicationRole>> _mockRoleManager;
    private readonly Mock<IHttpContextAccessor> _mockHttpContextAccessor;
    private readonly Mock<IPermissionRepository> _mockPermissionRepository;
    private readonly Mock<IUnitOfWork> _mockUnitOfWork;
    private readonly Mock<IEventPublisher> _mockEventPublisher;
    private readonly Mock<ILogSanitizer> _mockLogSanitizer;
    private readonly Mock<ILogger<UserService>> _mockLogger;
    private readonly UserService _userService;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserServiceTests"/> class, setting up mocks and the <see cref="UserService"/> under test.
    /// </summary>
    public UserServiceTests()
    {
        _mockUserRepository = new Mock<IUserRepository>();
        _mockRoleRepository = new Mock<IRoleRepository>();
        _mockUserManager = CreateMockUserManager();
        _mockRoleManager = CreateMockRoleManager();
        _mockHttpContextAccessor = new Mock<IHttpContextAccessor>();
        _mockPermissionRepository = new Mock<IPermissionRepository>();
        _mockUnitOfWork = new Mock<IUnitOfWork>();
        _mockEventPublisher = new Mock<IEventPublisher>();
        _mockLogSanitizer = new Mock<ILogSanitizer>();
        _mockLogSanitizer
            .Setup(s => s.Sanitize(It.IsAny<string?>()))
            .Returns((string? value) => value ?? string.Empty);
        _mockLogger = CreateMockLogger<UserService>();
        _mockUnitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());

        _userService = new UserService(
            _mockUserManager.Object,
            _mockRoleManager.Object,
            _mockUserRepository.Object,
            _mockRoleRepository.Object,
            Mapper,
            _mockUnitOfWork.Object,
            _mockEventPublisher.Object,
            _mockLogger.Object,
            _mockHttpContextAccessor.Object,
            _mockPermissionRepository.Object,
            _mockLogSanitizer.Object);
    }

    #region GetUserByIdAsync

    /// <summary>
    /// Verifies that with valid id results in should return mapped user when Get User By Id Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserByIdAsync_WithValidId_ShouldReturnMappedUser()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var user = new UserBuilder().WithId(userId).Build();
        var userDto = new UserDtoBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        MockMapper
            .Setup(x => x.Map<UserDto>(user))
            .Returns(userDto);

        // Act
        var result = await _userService.GetUserByIdAsync(userId);

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(userDto);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return null when Get User By Id Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserByIdAsync_WithInvalidId_ShouldReturnNull()
    {
        // Arrange
        var userId = Guid.NewGuid();

        _mockUserRepository
            .Setup(x => x.GetByIdAsync(userId))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.GetUserByIdAsync(userId);

        // Assert
        result.Should().BeNull();
        MockMapper.Verify(x => x.Map<UserDto>(It.IsAny<ApplicationUser>()), Times.Never);
    }

    /// <summary>
    /// Verifies that with repository exception results in should throw exception when Get User By Id Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserByIdAsync_WithRepositoryException_ShouldThrowException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var exception = new Exception("Database error");

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ThrowsAsync(exception);

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(async () => await _userService.GetUserByIdAsync(userId));
    }

    /// <summary>
    /// Verifies admin users receive all permissions from the permission repository.
    /// </summary>
    [Fact]
    public async Task GetUserByIdAsync_WhenUserIsAdmin_LoadsAllPermissions()
    {
        var userId = Guid.NewGuid();
        var user = new UserBuilder().WithId(userId).Build();
        var userDto = new UserDtoBuilder().WithId(userId).Build();
        var adminRole = new RoleBuilder().WithName("Admin").Build();
        var permissions = new List<Permission>
        {
            new(Guid.NewGuid()) { Module = "Users", Action = "Read" },
            new(Guid.NewGuid()) { Module = "Users", Action = "Write" }
        };

        _mockUserManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        MockMapper.Setup(x => x.Map<UserDto>(user)).Returns(userDto);
        _mockRoleRepository
            .Setup(r => r.GetRolesByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { adminRole });
        _mockPermissionRepository
            .Setup(p => p.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(permissions);

        var result = await _userService.GetUserByIdAsync(userId);

        result.Should().NotBeNull();
        result!.IsAdmin.Should().BeTrue();
        result.Permissions.Should().HaveCount(2);
        _mockPermissionRepository.Verify(p => p.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
        _mockRoleRepository.Verify(
            r => r.GetPermissionsForRoleAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    /// <summary>
    /// Verifies non-admin users hydrate permissions from roles and direct assignments.
    /// </summary>
    [Fact]
    public async Task GetUserByIdAsync_WhenUserIsNotAdmin_LoadsRoleAndDirectPermissions()
    {
        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var user = new UserBuilder().WithId(userId).Build();
        var userDto = new UserDtoBuilder().WithId(userId).Build();
        var role = new RoleBuilder().WithId(roleId).WithName("User").Build();
        var rolePermission = new Permission(Guid.NewGuid()) { Module = "Orders", Action = "Read" };
        var directPermission = new Permission(Guid.NewGuid()) { Module = "Orders", Action = "Write" };

        _mockUserManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(user);
        MockMapper.Setup(x => x.Map<UserDto>(user)).Returns(userDto);
        _mockRoleRepository
            .Setup(r => r.GetRolesByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { role });
        _mockRoleRepository
            .Setup(r => r.GetPermissionsForRoleAsync(roleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { rolePermission });
        _mockPermissionRepository
            .Setup(p => p.GetAllPermissionsByUserId(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { directPermission });

        var result = await _userService.GetUserByIdAsync(userId);

        result.Should().NotBeNull();
        result!.IsAdmin.Should().BeFalse();
        result.Permissions.Should().HaveCount(2);
        _mockPermissionRepository.Verify(p => p.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region GetUserByEmailAsync

    /// <summary>
    /// Verifies that with valid email results in should return mapped user when Get User By Email Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserByEmailAsync_WithValidEmail_ShouldReturnMappedUser()
    {
        // Arrange
        var email = "test@example.com";
        var user = new UserBuilder().WithEmail(email).Build();
        var userDto = new UserDtoBuilder().WithEmail(email).Build();

        _mockUserManager
            .Setup(x => x.FindByEmailAsync(email))
            .ReturnsAsync(user);

        MockMapper
            .Setup(x => x.Map<UserDto>(user))
            .Returns(userDto);

        // Act
        var result = await _userService.GetUserByEmailAsync(email);

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(userDto);
    }

    /// <summary>
    /// Verifies that with invalid email results in should return null when Get User By Email Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserByEmailAsync_WithInvalidEmail_ShouldReturnNull()
    {
        // Arrange
        var email = "nonexistent@example.com";

        _mockUserManager
            .Setup(x => x.FindByEmailAsync(email))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.GetUserByEmailAsync(email);

        // Assert
        result.Should().BeNull();
        MockMapper.Verify(x => x.Map<UserDto>(It.IsAny<ApplicationUser>()), Times.Never);
    }

    #endregion

    #region GetAllUsersAsync

    /// <summary>
    /// Verifies that Get All Users Async should return mapped users.
    /// </summary>
    [Fact]
    public async Task GetAllUsersAsync_ShouldReturnMappedUsers()
    {
        // Arrange
        var users = new List<ApplicationUser>
        {
            new UserBuilder().WithEmail("user1@example.com").Build(),
            new UserBuilder().WithEmail("user2@example.com").Build()
        };

        var userDtos = new List<UserDto>
        {
            new UserDtoBuilder().WithEmail("user1@example.com").Build(),
            new UserDtoBuilder().WithEmail("user2@example.com").Build()
        };

        _mockUserRepository
            .Setup(x => x.GetAllAsync())
            .ReturnsAsync(users);

        MockMapper
            .Setup(x => x.Map<IEnumerable<UserDto>>(users))
            .Returns(userDtos);

        // Act
        var result = await _userService.GetAllUsersAsync();

        // Assert
        result.Should().NotBeNull();
        result.Should().HaveCount(2);
        result.Should().BeEquivalentTo(userDtos);
    }

    /// <summary>
    /// Verifies that with repository exception results in should throw exception when Get All Users Async is called.
    /// </summary>
    [Fact]
    public async Task GetAllUsersAsync_WithRepositoryException_ShouldThrowException()
    {
        // Arrange
        var exception = new Exception("Database error");

        _mockUserRepository
            .Setup(x => x.GetAllAsync())
            .ThrowsAsync(exception);

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(async () => await _userService.GetAllUsersAsync());
    }

    #endregion

    #region UpdateUserAsync

    /// <summary>
    /// Verifies that with valid id and dto results in should update and return true when Update User Async is called.
    /// </summary>
    [Fact]
    public async Task UpdateUserAsync_WithValidIdAndDto_ShouldUpdateAndReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var updateDto = new UpdateUserDto
        {
            FirstName = "UpdatedFirst",
            LastName = "UpdatedLast",
            Email = "updated@example.com"
        };

        var existingUser = new UserBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(existingUser);

        _mockUserManager
            .Setup(x => x.SetEmailAsync(existingUser, updateDto.Email))
            .ReturnsAsync(IdentityResult.Success);
        _mockUserManager
            .Setup(x => x.SetUserNameAsync(existingUser, updateDto.Email))
            .ReturnsAsync(IdentityResult.Success);
        _mockUserManager
            .Setup(x => x.UpdateAsync(existingUser))
            .ReturnsAsync(IdentityResult.Success);

        MockMapper
            .Setup(x => x.Map(It.IsAny<UpdateUserDto>(), It.IsAny<ApplicationUser>()))
            .Returns(existingUser);

        // Act
        var result = await _userService.UpdateUserAsync(userId, updateDto);

        // Assert
        result.Should().BeTrue();
        existingUser.FirstName.Should().Be(updateDto.FirstName);
        existingUser.LastName.Should().Be(updateDto.LastName);
        _mockUserManager.Verify(x => x.SetEmailAsync(existingUser, updateDto.Email), Times.Once);
        _mockUserManager.Verify(x => x.SetUserNameAsync(existingUser, updateDto.Email), Times.Once);
        _mockUserManager.Verify(x => x.UpdateAsync(existingUser), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return false and log warning when Update User Async is called.
    /// </summary>
    [Fact]
    public async Task UpdateUserAsync_WithInvalidId_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var updateDto = new UpdateUserDto
        {
            FirstName = "UpdatedFirst",
            LastName = "UpdatedLast"
        };

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.UpdateUserAsync(userId, updateDto);

        // Assert
        result.Should().BeFalse();
        _mockUserManager.Verify(x => x.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    /// <summary>
    /// Verifies update returns false when the new email belongs to another user.
    /// </summary>
    [Fact]
    public async Task UpdateUserAsync_WhenEmailAlreadyInUse_ShouldReturnFalse()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var existingUser = new UserBuilder().WithId(userId).WithEmail("current@example.com").Build();
        var otherUser = new UserBuilder().WithId(otherUserId).WithEmail("taken@example.com").Build();
        var updateDto = new UpdateUserDto(Email: "taken@example.com", FirstName: "First", LastName: "Last");

        _mockUserManager.Setup(x => x.FindByIdAsync(userId.ToString())).ReturnsAsync(existingUser);
        _mockUserManager.Setup(x => x.FindByEmailAsync("taken@example.com")).ReturnsAsync(otherUser);

        var result = await _userService.UpdateUserAsync(userId, updateDto);

        result.Should().BeFalse();
        _mockUserManager.Verify(x => x.UpdateAsync(It.IsAny<ApplicationUser>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region CreateUserAsync

    /// <summary>
    /// Verifies CreateUserAsync maps and persists a new identity user.
    /// </summary>
    [Fact]
    public async Task CreateUserAsync_WithValidDto_ShouldCreateAndReturnUser()
    {
        var userId = Guid.NewGuid();
        var createDto = new CreateUserDto(userId)
        {
            Email = "new@example.com",
            Username = "newuser01",
            FirstName = "New",
            LastName = "User",
            Password = "Password1!"
        };
        var entity = new UserBuilder().WithId(userId).WithEmail(createDto.Email!).Build();
        var userDto = new UserDtoBuilder().WithId(userId).WithEmail(createDto.Email!).Build();

        MockMapper.Setup(x => x.Map<ApplicationUser>(createDto)).Returns(entity);
        _mockUserManager.Setup(x => x.CreateAsync(entity, createDto.Password)).ReturnsAsync(IdentityResult.Success);
        MockMapper.Setup(x => x.Map<UserDto>(entity)).Returns(userDto);

        var result = await _userService.CreateUserAsync(createDto);

        result.Should().BeEquivalentTo(userDto);
        _mockUserManager.Verify(x => x.CreateAsync(entity, createDto.Password), Times.Once);
    }

    /// <summary>
    /// Verifies CreateUserAsync returns null when Identity creation fails.
    /// </summary>
    [Fact]
    public async Task CreateUserAsync_WhenIdentityFails_ShouldReturnNull()
    {
        var userId = Guid.NewGuid();
        var createDto = new CreateUserDto(userId)
        {
            Email = "fail@example.com",
            Username = "failuser1",
            Password = "Password1!"
        };
        var entity = new UserBuilder().WithId(userId).Build();

        MockMapper.Setup(x => x.Map<ApplicationUser>(createDto)).Returns(entity);
        _mockUserManager
            .Setup(x => x.CreateAsync(entity, createDto.Password))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Duplicate email" }));

        var result = await _userService.CreateUserAsync(createDto);

        result.Should().BeNull();
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region GetAllUsersPaginatedAsync / QueryUsersAsync

    /// <summary>
    /// Verifies paginated users are mapped through the repository result.
    /// </summary>
    [Fact]
    public async Task GetAllUsersPaginatedAsync_ShouldReturnMappedPage()
    {
        var users = new List<ApplicationUser>
        {
            new UserBuilder().Build(),
            new UserBuilder().Build()
        };
        var dtos = new List<UserDto>
        {
            new UserDtoBuilder().Build(),
            new UserDtoBuilder().Build()
        };
        var page = new PaginatedResult<ApplicationUser>(users, 1, 10, 2);

        _mockUserRepository
            .Setup(r => r.GetAllPaginatedAsync(1, 10, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        MockMapper.Setup(x => x.Map<IEnumerable<UserDto>>(users)).Returns(dtos);

        var result = await _userService.GetAllUsersPaginatedAsync(1, 10);

        result.Items.Should().BeEquivalentTo(dtos);
        result.TotalCount.Should().Be(2);
        result.PageNumber.Should().Be(1);
    }

    /// <summary>
    /// Verifies QueryUsersAsync projects repository results into UserDto rows.
    /// </summary>
    [Fact]
    public async Task QueryUsersAsync_ShouldReturnProjectedDtos()
    {
        var user = new UserBuilder().WithEmail("query@example.com").Build();
        user.UserName = "queryuser";
        user.FirstName = "Query";
        user.LastName = "User";
        var page = new PaginatedResult<ApplicationUser>(new[] { user }, 1, 10, 1);
        var spec = new ApplicationUserQuerySpec(new QuerySpec());

        _mockUserRepository
            .Setup(r => r.QueryAsync(spec, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _userService.QueryUsersAsync(spec);

        result.Items.Should().HaveCount(1);
        result.Items.First().Email.Should().Be("query@example.com");
        result.Items.First().Username.Should().Be("queryuser");
        result.TotalCount.Should().Be(1);
    }

    #endregion

    #region ChangePasswordAsync

    /// <summary>
    /// Verifies that with valid credentials results in should return true when Change Password Async is called.
    /// </summary>
    [Fact]
    public async Task ChangePasswordAsync_WithValidCredentials_ShouldReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var currentPassword = "CurrentPassword123!";
        var newPassword = "NewPassword123!";

        var user = new UserBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.ChangePasswordAsync(user, currentPassword, newPassword))
            .ReturnsAsync(IdentityResult.Success);

        // Act
        var result = await _userService.ChangePasswordAsync(userId, currentPassword, newPassword);

        // Assert
        result.Should().BeTrue();
        _mockUserManager.Verify(x => x.ChangePasswordAsync(user, currentPassword, newPassword), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid current password results in should return false and log warning when Change Password Async is called.
    /// </summary>
    [Fact]
    public async Task ChangePasswordAsync_WithInvalidCurrentPassword_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var currentPassword = "WrongPassword";
        var newPassword = "NewPassword123!";

        var user = new UserBuilder().WithId(userId).Build();

        var identityErrors = new List<IdentityError>
        {
            new IdentityError { Code = "PasswordMismatch", Description = "Incorrect password" }
        };

        _mockUserRepository
            .Setup(x => x.GetByIdAsync(userId))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.ChangePasswordAsync(user, currentPassword, newPassword))
            .ReturnsAsync(IdentityResult.Failed(identityErrors.ToArray()));

        // Act
        var result = await _userService.ChangePasswordAsync(userId, currentPassword, newPassword);

        // Assert
        result.Should().BeFalse();
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region DeleteUserAsync

    /// <summary>
    /// Verifies that with valid id results in should delete and return true when Delete User Async is called.
    /// </summary>
    [Fact]
    public async Task DeleteUserAsync_WithValidId_ShouldDeleteAndReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var user = new UserBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.DeleteAsync(user))
            .ReturnsAsync(IdentityResult.Success);

        // Act
        var result = await _userService.DeleteUserAsync(userId);

        // Assert
        result.Should().BeTrue();
        _mockUserManager.Verify(x => x.DeleteAsync(user), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return false and log warning when Delete User Async is called.
    /// </summary>
    [Fact]
    public async Task DeleteUserAsync_WithInvalidId_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var userId = Guid.NewGuid();

        _mockUserRepository
            .Setup(x => x.GetByIdAsync(userId))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.DeleteUserAsync(userId);

        // Assert
        result.Should().BeFalse();
        _mockUserManager.Verify(x => x.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region AssignRoleAsync

    /// <summary>
    /// Verifies that with valid user and role results in should return true when Assign Role Async is called.
    /// </summary>
    [Fact]
    public async Task AssignRoleAsync_WithValidUserAndRole_ShouldReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var roleName = "Admin";

        var user = new UserBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _mockRoleManager
            .Setup(x => x.RoleExistsAsync(roleName))
            .ReturnsAsync(true);

        _mockUserManager
            .Setup(x => x.AddToRoleAsync(user, roleName))
            .ReturnsAsync(IdentityResult.Success);

        // Act
        var result = await _userService.AssignRoleAsync(userId, roleName);

        // Assert
        result.Should().BeTrue();
        _mockUserManager.Verify(x => x.AddToRoleAsync(user, roleName), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid role results in should return false and log warning when Assign Role Async is called.
    /// </summary>
    [Fact]
    public async Task AssignRoleAsync_WithInvalidRole_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var roleName = "NonExistentRole";

        var user = new UserBuilder().WithId(userId).Build();

        var identityErrors = new List<IdentityError>
        {
            new IdentityError { Code = "InvalidRoleName", Description = "Role does not exist" }
        };

        _mockUserRepository
            .Setup(x => x.GetByIdAsync(userId))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.AddToRoleAsync(user, roleName))
            .ReturnsAsync(IdentityResult.Failed(identityErrors.ToArray()));

        // Act
        var result = await _userService.AssignRoleAsync(userId, roleName);

        // Assert
        result.Should().BeFalse();
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region RemoveRoleAsync

    /// <summary>
    /// Verifies that with valid user and role results in should return true when Remove Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemoveRoleAsync_WithValidUserAndRole_ShouldReturnTrue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var roleName = "ApplicationUser";

        var user = new UserBuilder().WithId(userId).Build();

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.RemoveFromRoleAsync(user, roleName))
            .ReturnsAsync(IdentityResult.Success);

        // Act
        var result = await _userService.RemoveRoleAsync(userId, roleName);

        // Assert
        result.Should().BeTrue();
        _mockUserManager.Verify(x => x.RemoveFromRoleAsync(user, roleName), Times.Once);
    }

    #endregion

    #region GetUserRolesAsync

    /// <summary>
    /// Verifies that with valid user id results in should return user roles when Get User Roles Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserRolesAsync_WithValidUserId_ShouldReturnUserRoles()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var user = new UserBuilder().WithId(userId).Build();
        var roles = new List<string> { "Admin", "ApplicationUser" };

        _mockUserManager
            .Setup(x => x.FindByIdAsync(userId.ToString()))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(roles);

        var roleEntities = new List<ApplicationRole>
        {
            new RoleBuilder().WithName("Admin").Build(),
            new RoleBuilder().WithName("ApplicationUser").Build()
        };

        _mockRoleManager
            .Setup(x => x.FindByNameAsync("Admin"))
            .ReturnsAsync(roleEntities[0]);

        _mockRoleManager
            .Setup(x => x.FindByNameAsync("ApplicationUser"))
            .ReturnsAsync(roleEntities[1]);

        MockMapper
            .Setup(x => x.Map<RoleDto>(It.IsAny<ApplicationRole>()))
            .Returns((ApplicationRole r) => new RoleDtoBuilder().WithName(r.Name ?? "").Build());

        // Act
        var result = await _userService.GetUserRolesAsync(userId);

        // Assert
        result.Should().NotBeNull();
        result.Should().HaveCount(2);
    }

    /// <summary>
    /// Verifies that with invalid user id results in should return empty list and log warning when Get User Roles Async is called.
    /// </summary>
    [Fact]
    public async Task GetUserRolesAsync_WithInvalidUserId_ShouldReturnEmptyListAndLogWarning()
    {
        // Arrange
        var userId = Guid.NewGuid();

        _mockUserRepository
            .Setup(x => x.GetByIdAsync(userId))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.GetUserRolesAsync(userId);

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEmpty();
        _mockUserManager.Verify(x => x.GetRolesAsync(It.IsAny<ApplicationUser>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region GetCurrentUserAsync

    /// <summary>
    /// Verifies that with valid claims principal results in should return mapped user when Get Current User Async is called.
    /// </summary>
    [Fact]
    public async Task GetCurrentUserAsync_WithValidClaimsPrincipal_ShouldReturnMappedUser()
    {
        // Arrange
        var userId = Guid.NewGuid().ToString();
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, userId)
        };
        var claimsPrincipal = new ClaimsPrincipal(new ClaimsIdentity(claims));
        var httpContext = new DefaultHttpContext
        {
            User = claimsPrincipal
        };

        var user = new UserBuilder().WithId(Guid.Parse(userId)).Build();
        var userDto = new UserDtoBuilder().WithId(Guid.Parse(userId)).Build();

        _mockHttpContextAccessor
            .Setup(x => x.HttpContext)
            .Returns(httpContext);

        _mockUserManager
            .Setup(x => x.GetUserAsync(claimsPrincipal))
            .ReturnsAsync(user);

        _mockUserManager
            .Setup(x => x.GetRolesAsync(user))
            .ReturnsAsync(new List<string>());

        _mockRoleManager
            .Setup(x => x.FindByNameAsync(It.IsAny<string>()))
            .ReturnsAsync((ApplicationRole?)null);

        _mockPermissionRepository
            .Setup(x => x.GetAllPermissionsByUserId(user.Id))
            .ReturnsAsync(new List<Permission>());

        MockMapper
            .Setup(x => x.Map<UserDto>(user))
            .Returns(userDto);

        MockMapper
            .Setup(x => x.Map<RoleDto>(It.IsAny<ApplicationRole>()))
            .Returns((ApplicationRole r) => new RoleDtoBuilder().WithName(r.Name ?? "").Build());

        MockMapper
            .Setup(x => x.Map<List<RoleDto?>>(It.IsAny<IEnumerable<RoleDto>>()))
            .Returns((IEnumerable<RoleDto> roles) => roles.Select(r => (RoleDto?)r).ToList());

        MockMapper
            .Setup(x => x.Map<List<PermissionDto?>>(It.IsAny<IEnumerable<Permission>>()))
            .Returns(new List<PermissionDto?>());

        // Act
        var result = await _userService.GetCurrentUserAsync();

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(userDto);
    }

    /// <summary>
    /// Verifies that with invalid claims principal results in should return null when Get Current User Async is called.
    /// </summary>
    [Fact]
    public async Task GetCurrentUserAsync_WithInvalidClaimsPrincipal_ShouldReturnNull()
    {
        // Arrange
        var claimsPrincipal = new ClaimsPrincipal(new ClaimsIdentity());

        _mockUserManager
            .Setup(x => x.GetUserAsync(claimsPrincipal))
            .ReturnsAsync((ApplicationUser?)null);

        // Act
        var result = await _userService.GetCurrentUserAsync();

        // Assert
        result.Should().BeNull();
        MockMapper.Verify(x => x.Map<UserDto>(It.IsAny<ApplicationUser>()), Times.Never);
    }

    #endregion

    #region Helper Methods

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    private static Mock<RoleManager<ApplicationRole>> CreateMockRoleManager()
    {
        var store = new Mock<IRoleStore<ApplicationRole>>();
        return new Mock<RoleManager<ApplicationRole>>(store.Object, null!, null!, null!, null!);
    }

    #endregion
}
