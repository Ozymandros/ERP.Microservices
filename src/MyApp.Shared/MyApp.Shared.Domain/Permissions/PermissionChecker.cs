using Microsoft.AspNetCore.Http;
using MyApp.Shared.Domain.Messaging;
using MyApp.Shared.Domain.Constants;
using MyApp.Shared.Domain.Authentication;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc;

namespace MyApp.Shared.Domain.Permissions;

/// <summary>
/// Service for checking user permissions across microservices
/// </summary>
public class PermissionChecker : IPermissionChecker
{
    private readonly IServiceInvoker _serviceInvoker;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the PermissionChecker class.
    /// </summary>
    /// <param name="serviceInvoker">The service Invoker.</param>
    /// <param name="httpContextAccessor">The http Context Accessor.</param>
    public PermissionChecker(IServiceInvoker serviceInvoker, IHttpContextAccessor httpContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(serviceInvoker);
        ArgumentNullException.ThrowIfNull(httpContextAccessor);

        _serviceInvoker = serviceInvoker;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Determines whether permission asynchronously.
    /// </summary>
    /// <param name="userId">The user Id.</param>
    /// <param name="module">The module.</param>
    /// <param name="action">The action.</param>
    /// <param name="authHeader">The authorization header.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains <c>true</c> if successful; otherwise, <c>false</c>.</returns>
    public async Task<bool> HasPermissionAsync(Guid userId, string module, string action, [FromHeader(Name = "Authorization")] string authHeader)
    {
        var query = new Dictionary<string, string?>
        {
            ["userId"] = userId.ToString(),
            ["module"] = module,
            ["action"] = action
        };

        // 1. Create the request manually
        var request = _serviceInvoker.CreateRequest(
            ServiceNames.Auth,
            "api/internal/permissions/check",
            HttpMethod.Get,
            null,
            query);

        AttachBearerToken(request, authHeader);

        // 3. Make the call via Dapr
        try
        {
            var result = await _serviceInvoker.InvokeAsync<bool>(request);
            return result;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines whether permission asynchronously.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <param name="action">The action.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains <c>true</c> if successful; otherwise, <c>false</c>.</returns>
    public async Task<bool> HasPermissionAsync(string module, string action, [FromHeader(Name = "Authorization")] string authHeader)
    {
        if (string.IsNullOrEmpty(module))
            throw new ArgumentException($"'{nameof(module)}' cannot be null or empty.", nameof(module));
        if (string.IsNullOrEmpty(action))
            throw new ArgumentException($"'{nameof(action)}' cannot be null or empty.", nameof(action));

        var userId = GetUserIdFromHttpContext();
        if (userId.HasValue)
            return await HasPermissionAsync(userId.Value, module, action, authHeader);

        var query = new Dictionary<string, string?>
        {
            ["module"] = module,
            ["action"] = action
        };

        // 1. Create the request
        using var request = _serviceInvoker.CreateRequest(
            ServiceNames.Auth,
            "api/internal/permissions/check",
            HttpMethod.Get,
            null,
            query);

        AttachBearerToken(request);

        // 3. Make the call via Dapr
        try
        {
            var result = await _serviceInvoker.InvokeAsync<bool>(request);
            return result;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void AttachBearerToken(HttpRequestMessage request, [FromHeader(Name = "Authorization")] string authHeader)
    {
        if (string.IsNullOrEmpty(authHeader))
            return;

        var token = BearerTokenHelper.ExtractToken(authHeader);
        if (string.IsNullOrWhiteSpace(token))
            return;

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private Guid? GetUserIdFromHttpContext()
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user?.Identity?.IsAuthenticated is not true)
            return null;

        var id = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? user.FindFirst("sub")?.Value;

        return Guid.TryParse(id, out var userId) ? userId : null;
    }
}
