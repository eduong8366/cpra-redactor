namespace Redactor.Application.Common;

/// <summary>The signed-in user for the current operation, or nobody.</summary>
public interface ICurrentUser
{
    string? UserId { get; }

    /// <summary>The user's highest role (Supervisor over Staff), or null.</summary>
    string? Role { get; }

    /// <summary>Ties the audit row to the request trace.</summary>
    string? CorrelationId { get; }
}
