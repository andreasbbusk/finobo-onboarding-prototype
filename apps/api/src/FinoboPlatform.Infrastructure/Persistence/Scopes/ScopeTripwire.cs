namespace FinoboPlatform.Infrastructure.Persistence.Scopes;

/// <summary>Whether <see cref="RequireScopeInterceptor"/> is wired into the context.</summary>
public enum ScopeTripwire
{
    /// <summary>A forgotten scope is answered by the database with <c>42501</c>.</summary>
    Disarmed,

    /// <summary>A forgotten scope throws before it reaches the database, naming the SQL.</summary>
    Armed,
}
