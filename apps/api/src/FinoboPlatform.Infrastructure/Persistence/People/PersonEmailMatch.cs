using System.Linq.Expressions;
using FinoboPlatform.Infrastructure.Persistence.Entities;

namespace FinoboPlatform.Infrastructure.Persistence.People;

/// <summary>Case-insensitive email match.</summary>
internal static class PersonEmailMatch
{
    internal static Expression<Func<Person, bool>> SameAs(string email)
    {
        // ToLower translates to the unique index; StringComparison does not.
#pragma warning disable CA1304, CA1311, CA1862
        return person => person.Email != null && person.Email.ToLower() == email.ToLower();
#pragma warning restore CA1304, CA1311, CA1862
    }
}
