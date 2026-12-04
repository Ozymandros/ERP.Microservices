namespace MyApp.Shared.Domain.Permissions;

/// <summary>
/// Provides permission checking functionality for module and action combinations.
/// </summary>
public interface IPermissionChecker
{
    /// <summary>
    /// Checks if a specific user has permission for a module and action.
    /// </summary>
    /// <param name="userId">The user identifier to check.</param>
    /// <param name="module">The permission module name.</param>
    /// <param name="action">The permission action name.</param>
    /// <param name="authHeader">Inbound <c>Authorization</c> header value to forward to Auth.</param>
    Task<bool> HasPermissionAsync(Guid userId, string module, string action, string authHeader);

    /// <summary>
    /// Checks if the current user has permission for a module and action.
    /// </summary>
    /// <param name="module">The permission module name.</param>
    /// <param name="action">The permission action name.</param>
    /// <param name="authHeader">Inbound <c>Authorization</c> header value to forward to Auth.</param>
    Task<bool> HasPermissionAsync(string module, string action, string authHeader);
}