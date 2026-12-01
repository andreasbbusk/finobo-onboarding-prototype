namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>
/// Drops the framework's routine breadcrumbs so an Issue's trail is the request's own story. See
/// <c>docs/api/shared/telemetry/sentry/pii-scrubber.md</c>.
/// </summary>
internal static class FrameworkBreadcrumbFilter
{
    private static readonly string[] FrameworkCategoryPrefixes = ["Microsoft.", "System."];

    /// <summary>The breadcrumb, or <see langword="null"/> to drop a framework crumb below Warning.</summary>
    internal static Breadcrumb? Filter(Breadcrumb breadcrumb)
    {
        ArgumentNullException.ThrowIfNull(breadcrumb);

        return IsFrameworkCategory(breadcrumb.Category) && breadcrumb.Level < BreadcrumbLevel.Warning
            ? null
            : breadcrumb;
    }

    private static bool IsFrameworkCategory(string? category) =>
        category is not null
        && FrameworkCategoryPrefixes.Any(prefix => category.StartsWith(prefix, StringComparison.Ordinal));
}
