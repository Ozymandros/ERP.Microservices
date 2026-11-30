using AutoMapper;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Moq;
using MyApp.Auth.Application.Contracts;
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
using MyApp.Shared.Domain.Specifications;
using Xunit;

namespace MyApp.Auth.Application.Tests.Services;

/// <summary>
/// Unit tests for Role Service.
/// </summary>
public class RoleServiceTests : BaseServiceTest
{
    private readonly Mock<IRoleRepository> _mockRoleRepository;
    private readonly Mock<RoleManager<ApplicationRole>> _mockRoleManager;
    private readonly Mock<UserManager<ApplicationUser>> _mockUserManager;
    private readonly Mock<IUserRepository> _mockUserRepository;
    private readonly Mock<IUnitOfWork> _mockUnitOfWork;
    private readonly Mock<IEventPublisher> _mockEventPublisher;
    private readonly Mock<ILogger<RoleService>> _mockLogger;
    private readonly RoleService _roleService;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoleServiceTests"/> class, setting up mocks and the <see cref="RoleService"/> under test.
    /// </summary>
    public RoleServiceTests()
    {
        _mockRoleRepository = new Mock<IRoleRepository>();
        _mockRoleManager = CreateMockRoleManager();
        _mockUserManager = CreateMockUserManager();
        _mockUserRepository = new Mock<IUserRepository>();
        _mockUnitOfWork = new Mock<IUnitOfWork>();
        _mockEventPublisher = new Mock<IEventPublisher>();
        _mockLogger = CreateMockLogger<RoleService>();
        _mockUnitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<EntityEntryDto>());

        _roleService = new RoleService(
            _mockRoleManager.Object,
            _mockUserManager.Object,
            _mockRoleRepository.Object,
            _mockUserRepository.Object,
            Mapper,
            _mockUnitOfWork.Object,
            _mockEventPublisher.Object,
            _mockLogger.Object);
    }

    #region GetAllRolesAsync

    /// <summary>
    /// Verifies that Get All Roles Async should return mapped roles.
    /// </summary>
    [Fact]
    public async Task GetAllRolesAsync_ShouldReturnMappedRoles()
    {
        // Arrange
        var roles = new List<ApplicationRole>
        {
            new RoleBuilder().WithName("Admin").Build(),
            new RoleBuilder().WithName("User").Build()
        };

        var roleDtos = new List<RoleDto>
        {
            new RoleDtoBuilder().WithName("Admin").Build(),
            new RoleDtoBuilder().WithName("User").Build()
        };

        _mockRoleRepository
            .Setup(x => x.GetAllAsync())
            .ReturnsAsync(roles);

        MockMapper
            .Setup(x => x.Map<IEnumerable<RoleDto>>(roles))
            .Returns(roleDtos);

        // Act
        var result = await _roleService.GetAllRolesAsync();

        // Assert
        result.Should().NotBeNull();
        result.Should().HaveCount(2);
        result.Should().BeEquivalentTo(roleDtos);
    }

    /// <summary>
    /// Verifies that with repository exception results in should throw exception when Get All Roles Async is called.
    /// </summary>
    [Fact]
    public async Task GetAllRolesAsync_WithRepositoryException_ShouldThrowException()
    {
        // Arrange
        var exception = new Exception("Database error");

        _mockRoleRepository
            .Setup(x => x.GetAllAsync())
            .ThrowsAsync(exception);

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(async () => await _roleService.GetAllRolesAsync());
    }

    #endregion

    #region GetRoleByIdAsync

    /// <summary>
    /// Verifies that with valid id results in should return mapped role when Get Role By Id Async is called.
    /// </summary>
    [Fact]
    public async Task GetRoleByIdAsync_WithValidId_ShouldReturnMappedRole()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var role = new RoleBuilder().WithId(roleId).WithName("Admin").Build();
        var roleDto = new RoleDtoBuilder().WithId(roleId).WithName("Admin").Build();

        _mockRoleManager
            .Setup(x => x.FindByIdAsync(roleId.ToString()))
            .ReturnsAsync(role);

        MockMapper
            .Setup(x => x.Map<RoleDto>(role))
            .Returns(roleDto);

        // Act
        var result = await _roleService.GetRoleByIdAsync(roleId);

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(roleDto);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return null when Get Role By Id Async is called.
    /// </summary>
    [Fact]
    public async Task GetRoleByIdAsync_WithInvalidId_ShouldReturnNull()
    {
        // Arrange
        var roleId = Guid.NewGuid();

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.GetRoleByIdAsync(roleId);

        // Assert
        result.Should().BeNull();
        MockMapper.Verify(x => x.Map<RoleDto>(It.IsAny<ApplicationRole>()), Times.Never);
    }

    #endregion

    #region CreateRoleAsync

    /// <summary>
    /// Verifies that with valid dto results in should create and return mapped role when Create Role Async is called.
    /// </summary>
    [Fact]
    public async Task CreateRoleAsync_WithValidDto_ShouldCreateAndReturnMappedRole()
    {
        // Arrange
        var createDto = new CreateRoleDto("NewRole", "New role description");

        var createdRole = new RoleBuilder()
            .WithName(createDto.Name)
            .WithDescription(createDto.Description ?? string.Empty)
            .Build();

        var roleDto = new RoleDtoBuilder()
            .WithName(createDto.Name)
            .WithDescription(createDto.Description ?? string.Empty)
            .Build();

        _mockRoleRepository
            .Setup(x => x.NameExistsAsync(createDto.Name))
            .ReturnsAsync(false);

        _mockRoleRepository
            .Setup(x => x.AddAsync(It.IsAny<ApplicationRole>()))
            .ReturnsAsync((ApplicationRole r) => r);

        MockMapper
            .Setup(x => x.Map<RoleDto>(It.IsAny<ApplicationRole>()))
            .Returns(roleDto);

        // Act
        var result = await _roleService.CreateRoleAsync(createDto);

        // Assert
        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(roleDto);
        _mockRoleRepository.Verify(x => x.AddAsync(It.Is<ApplicationRole>(r =>
            r.Name == createDto.Name &&
            r.Description == createDto.Description)), Times.Once);
        _mockUnitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that with duplicate name results in should return null and log warning when Create Role Async is called.
    /// </summary>
    [Fact]
    public async Task CreateRoleAsync_WithDuplicateName_ShouldReturnNullAndLogWarning()
    {
        // Arrange
        var createDto = new CreateRoleDto("ExistingRole", "Description");

        _mockRoleRepository
            .Setup(x => x.NameExistsAsync(createDto.Name))
            .ReturnsAsync(true);

        // Act
        var result = await _roleService.CreateRoleAsync(createDto);

        // Assert
        result.Should().BeNull();
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region UpdateRoleAsync

    /// <summary>
    /// Verifies that with valid id and dto results in should update and return true when Update Role Async is called.
    /// </summary>
    [Fact]
    public async Task UpdateRoleAsync_WithValidIdAndDto_ShouldUpdateAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var updateDto = new CreateRoleDto("UpdatedRole", "Updated description");

        var existingRole = new RoleBuilder().WithId(roleId).Build();

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync(existingRole);

        _mockRoleRepository
            .Setup(x => x.UpdateAsync(existingRole))
            .ReturnsAsync(existingRole);

        // Act
        var result = await _roleService.UpdateRoleAsync(roleId, updateDto);

        // Assert
        result.Should().BeTrue();
        existingRole.Name.Should().Be(updateDto.Name);
        existingRole.Description.Should().Be(updateDto.Description);
        _mockRoleRepository.Verify(x => x.UpdateAsync(existingRole), Times.Once);
        _mockUnitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return false and log warning when Update Role Async is called.
    /// </summary>
    [Fact]
    public async Task UpdateRoleAsync_WithInvalidId_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var updateDto = new CreateRoleDto("UpdatedRole", "Updated description");

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.UpdateRoleAsync(roleId, updateDto);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.UpdateAsync(It.IsAny<ApplicationRole>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region DeleteRoleAsync

    /// <summary>
    /// Verifies that with valid id results in should delete and return true when Delete Role Async is called.
    /// </summary>
    [Fact]
    public async Task DeleteRoleAsync_WithValidId_ShouldDeleteAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync(role);

        _mockRoleRepository
            .Setup(x => x.DeleteAsync(role))
            .Returns(Task.CompletedTask);

        // Act
        var result = await _roleService.DeleteRoleAsync(roleId);

        // Assert
        result.Should().BeTrue();
        _mockRoleRepository.Verify(x => x.DeleteAsync(role), Times.Once);
        _mockUnitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid id results in should return false and log warning when Delete Role Async is called.
    /// </summary>
    [Fact]
    public async Task DeleteRoleAsync_WithInvalidId_ShouldReturnFalseAndLogWarning()
    {
        // Arrange
        var roleId = Guid.NewGuid();

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.DeleteRoleAsync(roleId);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.DeleteAsync(It.IsAny<ApplicationRole>()), Times.Never);
        VerifyLoggerCalled(_mockLogger, LogLevel.Warning, Times.Once());
    }

    #endregion

    #region AddPermissionToRole

    /// <summary>
    /// Verifies that with valid ids results in should add permission and return true when Add Permission To Role is called.
    /// </summary>
    [Fact]
    public async Task AddPermissionToRole_WithValidIds_ShouldAddPermissionAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var createDto = new CreateRolePermissionDto(roleId, permissionId);
        var role = new RoleBuilder().WithId(roleId).Build();
        role.RolePermissions = new List<RolePermission>();

        _mockRoleRepository
            .Setup(x => x.GetByIdAsync(roleId))
            .ReturnsAsync(role);

        _mockRoleRepository
            .Setup(x => x.HasPermissionAsync(roleId, permissionId))
            .ReturnsAsync(false);

        _mockRoleRepository
            .Setup(x => x.UpdateAsync(role))
            .ReturnsAsync(role);

        // Act
        var result = await _roleService.AddPermissionToRole(createDto);

        // Assert
        result.Should().BeTrue();
    }

    #endregion

    #region RemovePermissionFromRoleAsync

    /// <summary>
    /// Verifies that with valid ids results in should remove permission and return true when Remove Permission From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionFromRoleAsync_WithValidIds_ShouldRemovePermissionAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var deleteDto = new DeleteRolePermissionDto(roleId, permissionId);
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleManager.Setup(x => x.FindByIdAsync(roleId.ToString())).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId)).ReturnsAsync(true);
        _mockRoleRepository.Setup(x => x.RemovePermissionFromRoleAsync(roleId, permissionId)).ReturnsAsync(true);

        // Act
        var result = await _roleService.RemovePermissionFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeTrue();
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(roleId, permissionId), Times.Once);
    }

    /// <summary>
    /// Verifies that with role not found results in should return false when Remove Permission From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionFromRoleAsync_WithRoleNotFound_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var deleteDto = new DeleteRolePermissionDto(roleId, permissionId);

        _mockRoleManager.Setup(x => x.FindByIdAsync(roleId.ToString())).ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.RemovePermissionFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that with permission not assigned results in should return false when Remove Permission From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionFromRoleAsync_WithPermissionNotAssigned_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();
        var deleteDto = new DeleteRolePermissionDto(roleId, permissionId);
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleManager.Setup(x => x.FindByIdAsync(roleId.ToString())).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId)).ReturnsAsync(false);

        // Act
        var result = await _roleService.RemovePermissionFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    #endregion

    #region HasPermissionAsync

    /// <summary>
    /// Verifies that with valid role and permission results in should return true when Has Permission Async is called.
    /// </summary>
    [Fact]
    public async Task HasPermissionAsync_WithValidRoleAndPermission_ShouldReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();

        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId)).ReturnsAsync(true);

        // Act
        var result = await _roleService.HasPermissionAsync(roleId, permissionId);

        // Assert
        result.Should().BeTrue();
        _mockRoleRepository.Verify(x => x.HasPermissionAsync(roleId, permissionId), Times.Once);
    }

    /// <summary>
    /// Verifies that with invalid role or permission results in should return false when Has Permission Async is called.
    /// </summary>
    [Fact]
    public async Task HasPermissionAsync_WithInvalidRoleOrPermission_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId = Guid.NewGuid();

        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId)).ReturnsAsync(false);

        // Act
        var result = await _roleService.HasPermissionAsync(roleId, permissionId);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.HasPermissionAsync(roleId, permissionId), Times.Once);
    }

    #endregion

    #region GetPermissionsForRoleAsync

    /// <summary>
    /// Verifies that with valid role id results in should return mapped permissions when Get Permissions For Role Async is called.
    /// </summary>
    [Fact]
    public async Task GetPermissionsForRoleAsync_WithValidRoleId_ShouldReturnMappedPermissions()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissions = new List<Permission>
    {
        new PermissionBuilder().WithModule("Orders").WithAction("Create").Build(),
        new PermissionBuilder().WithModule("Orders").WithAction("Read").Build()
    };

        var permissionDtos = new List<PermissionDto>
    {
        new PermissionDtoBuilder().WithModule("Orders").WithAction("Create").Build(),
        new PermissionDtoBuilder().WithModule("Orders").WithAction("Read").Build()
    };

        _mockRoleRepository
            .Setup(x => x.GetPermissionsForRoleAsync(roleId))
            .ReturnsAsync(permissions);

        MockMapper
            .Setup(x => x.Map<IEnumerable<PermissionDto>>(permissions))
            .Returns(permissionDtos);

        // Act
        var result = await _roleService.GetPermissionsForRoleAsync(roleId);

        // Assert
        result.Should().NotBeNull();
        result.Should().HaveCount(2);
        result.Should().BeEquivalentTo(permissionDtos);
    }

    /// <summary>
    /// Verifies that with repository exception results in should throw exception when Get Permissions For Role Async is called.
    /// </summary>
    [Fact]
    public async Task GetPermissionsForRoleAsync_WithRepositoryException_ShouldThrowException()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var exception = new Exception("Database error");

        _mockRoleRepository
            .Setup(x => x.GetPermissionsForRoleAsync(roleId))
            .ThrowsAsync(exception);

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(async () => await _roleService.GetPermissionsForRoleAsync(roleId));
    }

    #endregion

    #region Bulk AddPermissionsToRole

    /// <summary>
    /// Verifies that with valid ids results in should add permissions and return true when Add Permissions To Role is called.
    /// </summary>
    [Fact]
    public async Task AddPermissionsToRole_WithValidIds_ShouldAddPermissionsAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var createDto = new CreateRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();
        role.RolePermissions = new List<RolePermission>();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.UpdateAsync(role)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, It.IsAny<Guid>())).ReturnsAsync(false);

        // Act
        var result = await _roleService.AddPermissionsToRole(createDto);

        // Assert
        result.Should().BeTrue();
        role.RolePermissions.Should().HaveCount(2);
        _mockRoleRepository.Verify(x => x.UpdateAsync(role), Times.Once);
        _mockUnitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that with role not found results in should return false when Add Permissions To Role is called.
    /// </summary>
    [Fact]
    public async Task AddPermissionsToRole_WithRoleNotFound_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid() };
        var createDto = new CreateRolePermissionsDto(roleId, permissionIds);

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.AddPermissionsToRole(createDto);

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that with duplicate permissions results in should skip duplicates when Add Permissions To Role is called.
    /// </summary>
    [Fact]
    public async Task AddPermissionsToRole_WithDuplicatePermissions_ShouldSkipDuplicates()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId1 = Guid.NewGuid();
        var permissionId2 = Guid.NewGuid();
        var permissionIds = new List<Guid> { permissionId1, permissionId2 };
        var createDto = new CreateRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();
        role.RolePermissions = new List<RolePermission>();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.UpdateAsync(role)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId1)).ReturnsAsync(true); // Already exists
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId2)).ReturnsAsync(false); // New

        // Act
        var result = await _roleService.AddPermissionsToRole(createDto);

        // Assert
        result.Should().BeTrue();
        role.RolePermissions.Should().HaveCount(1); // Only one new permission added
    }

    /// <summary>
    /// Verifies that with all duplicates results in should return false when Add Permissions To Role is called.
    /// </summary>
    [Fact]
    public async Task AddPermissionsToRole_WithAllDuplicates_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var createDto = new CreateRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();
        role.RolePermissions = new List<RolePermission>();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, It.IsAny<Guid>())).ReturnsAsync(true); // All duplicates

        // Act
        var result = await _roleService.AddPermissionsToRole(createDto);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.UpdateAsync(It.IsAny<ApplicationRole>()), Times.Never);
    }

    #endregion

    #region Bulk RemovePermissionsFromRole

    /// <summary>
    /// Verifies that with valid ids results in should remove permissions and return true when Remove Permissions From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionsFromRoleAsync_WithValidIds_ShouldRemovePermissionsAndReturnTrue()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var deleteDto = new DeleteRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, It.IsAny<Guid>())).ReturnsAsync(true);
        _mockRoleRepository.Setup(x => x.RemovePermissionFromRoleAsync(roleId, It.IsAny<Guid>())).ReturnsAsync(true);

        // Act
        var result = await _roleService.RemovePermissionsFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeTrue();
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(roleId, It.IsAny<Guid>()), Times.Exactly(2));
        _mockUnitOfWork.Verify(x => x.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that with role not found results in should return false when Remove Permissions From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionsFromRoleAsync_WithRoleNotFound_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid() };
        var deleteDto = new DeleteRolePermissionsDto(roleId, permissionIds);

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.RemovePermissionsFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that with some not found results in should remove only existing when Remove Permissions From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionsFromRoleAsync_WithSomeNotFound_ShouldRemoveOnlyExisting()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionId1 = Guid.NewGuid();
        var permissionId2 = Guid.NewGuid();
        var permissionIds = new List<Guid> { permissionId1, permissionId2 };
        var deleteDto = new DeleteRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId1)).ReturnsAsync(true);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, permissionId2)).ReturnsAsync(false); // Not found
        _mockRoleRepository.Setup(x => x.RemovePermissionFromRoleAsync(roleId, permissionId1)).ReturnsAsync(true);

        // Act
        var result = await _roleService.RemovePermissionsFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeTrue();
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(roleId, permissionId1), Times.Once);
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(roleId, permissionId2), Times.Never);
    }

    /// <summary>
    /// Verifies that with all not found results in should return false when Remove Permissions From Role Async is called.
    /// </summary>
    [Fact]
    public async Task RemovePermissionsFromRoleAsync_WithAllNotFound_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var permissionIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var deleteDto = new DeleteRolePermissionsDto(roleId, permissionIds);
        var role = new RoleBuilder().WithId(roleId).Build();

        _mockRoleRepository.Setup(x => x.GetByIdAsync(roleId)).ReturnsAsync(role);
        _mockRoleRepository.Setup(x => x.HasPermissionAsync(roleId, It.IsAny<Guid>())).ReturnsAsync(false); // All not found

        // Act
        var result = await _roleService.RemovePermissionsFromRoleAsync(deleteDto);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(x => x.RemovePermissionFromRoleAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    #endregion
    #region Helper Methods

    private static Mock<RoleManager<ApplicationRole>> CreateMockRoleManager()
    {
        var store = new Mock<IRoleStore<ApplicationRole>>();
        return new Mock<RoleManager<ApplicationRole>>(store.Object, null!, null!, null!, null!);
    }

    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    #endregion

    /// <summary>
    /// Verifies that Add Permission To Role returns false and does not touch permissions when the role does not exist.
    /// </summary>
    [Fact]
    public async Task AddPermissionToRole_WithRoleNotFound_ShouldReturnFalse()
    {
        // Arrange
        var roleId = Guid.NewGuid();
        var createDto = new CreateRolePermissionDto(roleId, Guid.NewGuid());
        _mockRoleRepository.Setup(r => r.GetByIdAsync(roleId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ApplicationRole?)null);

        // Act
        var result = await _roleService.AddPermissionToRole(createDto);

        // Assert
        result.Should().BeFalse();
        _mockRoleRepository.Verify(r => r.HasPermissionAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    #region GetRoleByName / Paginated / Query / UsersInRole

    /// <summary>
    /// Verifies GetRoleByNameAsync maps a role found by RoleManager.
    /// </summary>
    [Fact]
    public async Task GetRoleByNameAsync_WithExistingName_ShouldReturnMappedRole()
    {
        var role = new RoleBuilder().WithName("Manager").Build();
        var roleDto = new RoleDtoBuilder().WithName("Manager").Build();
        _mockRoleManager.Setup(m => m.FindByNameAsync("Manager")).ReturnsAsync(role);
        MockMapper.Setup(m => m.Map<RoleDto>(role)).Returns(roleDto);

        var result = await _roleService.GetRoleByNameAsync("Manager");

        result.Should().BeEquivalentTo(roleDto);
    }

    /// <summary>
    /// Verifies GetRoleByNameAsync returns null when the role does not exist.
    /// </summary>
    [Fact]
    public async Task GetRoleByNameAsync_WithMissingName_ShouldReturnNull()
    {
        _mockRoleManager.Setup(m => m.FindByNameAsync("Missing")).ReturnsAsync((ApplicationRole?)null);

        var result = await _roleService.GetRoleByNameAsync("Missing");

        result.Should().BeNull();
    }

    /// <summary>
    /// Verifies GetAllRolesPaginatedAsync maps repository pages to RoleDto.
    /// </summary>
    [Fact]
    public async Task GetAllRolesPaginatedAsync_ShouldReturnMappedPage()
    {
        var roles = new List<ApplicationRole>
        {
            new RoleBuilder().WithName("Admin").Build(),
            new RoleBuilder().WithName("User").Build()
        };
        var roleDtos = new List<RoleDto>
        {
            new RoleDtoBuilder().WithName("Admin").Build(),
            new RoleDtoBuilder().WithName("User").Build()
        };
        var page = new PaginatedResult<ApplicationRole>(roles, 1, 10, 2);

        _mockRoleRepository
            .Setup(r => r.GetAllPaginatedAsync(1, 10, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);
        MockMapper.Setup(m => m.Map<IEnumerable<RoleDto>>(roles)).Returns(roleDtos);

        var result = await _roleService.GetAllRolesPaginatedAsync(1, 10);

        result.Items.Should().BeEquivalentTo(roleDtos);
        result.TotalCount.Should().Be(2);
    }

    /// <summary>
    /// Verifies QueryRolesAsync projects repository results into RoleDto rows.
    /// </summary>
    [Fact]
    public async Task QueryRolesAsync_ShouldReturnProjectedDtos()
    {
        var role = new RoleBuilder().WithName("Analyst").Build();
        role.Description = "Reports";
        var page = new PaginatedResult<ApplicationRole>(new[] { role }, 1, 5, 1);
        var spec = new RoleQuerySpec(new QuerySpec());

        _mockRoleRepository
            .Setup(r => r.QueryAsync(spec, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await _roleService.QueryRolesAsync(spec);

        result.Items.Should().HaveCount(1);
        result.Items.First().Name.Should().Be("Analyst");
        result.TotalCount.Should().Be(1);
    }

    /// <summary>
    /// Verifies GetUsersInRoleAsync maps users returned by the user repository.
    /// </summary>
    [Fact]
    public async Task GetUsersInRoleAsync_ShouldReturnMappedUsers()
    {
        var users = new List<ApplicationUser>
        {
            new UserBuilder().WithEmail("a@example.com").Build(),
            new UserBuilder().WithEmail("b@example.com").Build()
        };
        var userDtos = new List<UserDto>
        {
            new UserDtoBuilder().WithEmail("a@example.com").Build(),
            new UserDtoBuilder().WithEmail("b@example.com").Build()
        };

        _mockUserRepository
            .Setup(r => r.GetByRoleAsync("Admin", It.IsAny<CancellationToken>()))
            .ReturnsAsync(users);
        MockMapper.Setup(m => m.Map<IEnumerable<UserDto>>(users)).Returns(userDtos);

        var result = await _roleService.GetUsersInRoleAsync("Admin");

        result.Should().BeEquivalentTo(userDtos);
    }

    #endregion
}
