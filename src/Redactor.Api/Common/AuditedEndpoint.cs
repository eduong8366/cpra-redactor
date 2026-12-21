namespace Redactor.Api.Common;

/// <summary>
/// Marks an endpoint that writes an audit event. A test asserts that every mutating API endpoint carries it,
/// so a new endpoint cannot skip the audit log unnoticed.
/// </summary>
public sealed record AuditedEndpointMetadata(string Action);

public static class AuditedEndpointExtensions
{
    public static TBuilder Audited<TBuilder>(this TBuilder builder, string action)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AuditedEndpointMetadata(action));
}
