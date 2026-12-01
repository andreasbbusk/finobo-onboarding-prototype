using FinoboPlatform.Infrastructure.Persistence.Entities;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>The valuation filter the dashboard reads by.</summary>
internal static class PropertyValueQueries
{
    // deleted_at is filtered here because property_value's own policy ignores it, so the read means the same
    // in the caller's scope and the backend's.
    /// <summary>The valuations of every live property the person is linked to.</summary>
    internal static IQueryable<PropertyValue> OfLivePropertiesOf(this IQueryable<PropertyValue> valuations, Guid personId) =>
        valuations.Where(valuation =>
            valuation.Property.DeletedAt == null
            && valuation.Property.People.Any(person => person.Id == personId));
}
