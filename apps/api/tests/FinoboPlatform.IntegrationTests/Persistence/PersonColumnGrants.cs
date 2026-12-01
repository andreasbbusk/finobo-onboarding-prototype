using System.Globalization;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// Updates exactly one column of one person row, and answers with the number of rows the
/// statement changed.
/// </summary>
internal delegate Task<int> WritePersonColumn(
    PlatformDbContext db,
    Guid personId,
    CancellationToken cancellationToken);

/// <summary>
/// Reads that same column back as text, so one assertion shape covers the text, integer and
/// uuid columns alike.
/// </summary>
internal delegate Task<string?> ReadPersonColumn(
    PlatformDbContext db,
    Guid personId,
    CancellationToken cancellationToken);

/// <summary>The eight <c>platform.person</c> columns the column-level grant decides between, keyed by column name.</summary>
internal static class PersonColumnGrants
{
    /// <summary>
    /// The column every refusal case is paired with. It is inside the grant, so the same scope,
    /// row and statement shape are proven to work at the moment the refused column is refused.
    /// </summary>
    internal const string ControlColumn = "first_name";

    private const string FirstNameMarker = "Ada";
    private const string LastNameMarker = "Lovelace";
    private const string AddressMarker = "Isolationsvej 7";
    private const string CityMarker = "Aarhus";
    private const string EmailMarker = "column-grant@example.com";
    private const string PhoneMarker = "+4520000042";

    /// <summary>Inside <c>person_zip_code_4_digits</c>, so a refusal is never a check constraint.</summary>
    private const int ZipCodeMarker = 8000;

    /// <summary>
    /// The five columns <c>grant update (first_name, last_name, address, zip_code, city) on
    /// table platform.person to authenticated</c> names.
    /// </summary>
    internal static IReadOnlyDictionary<string, PersonColumn> Granted { get; } =
        new Dictionary<string, PersonColumn>(StringComparer.Ordinal)
        {
            ["first_name"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.FirstName, FirstNameMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.FirstName), token),
                FirstNameMarker),
            ["last_name"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastName, LastNameMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.LastName), token),
                LastNameMarker),
            ["address"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Address, AddressMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.Address), token),
                AddressMarker),
            ["zip_code"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.ZipCode, ZipCodeMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.ZipCode), token),
                ZipCodeMarker.ToString(CultureInfo.InvariantCulture)),
            ["city"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.City, CityMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.City), token),
                CityMarker),
        };

    /// <summary>The three columns the same statement may not touch: the two contact details and the account link.</summary>
    internal static IReadOnlyDictionary<string, PersonColumn> Refused { get; } =
        new Dictionary<string, PersonColumn>(StringComparer.Ordinal)
        {
            ["email"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Email, EmailMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.Email), token),
                EmailMarker),
            ["phone"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Phone, PhoneMarker), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.Phone), token),
                PhoneMarker),

            // NULL rather than another uuid: auth_user_id is unique, so a real value would
            // fail on the index instead of the grant.
            ["auth_user_id"] = new(
                (db, personId, token) => Row(db, personId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.AuthUserId, (Guid?)null), token),
                (db, personId, token) => TextOf(Row(db, personId).Select(row => row.AuthUserId), token),
                null),
        };

    /// <summary>The <see cref="ControlColumn"/> entry, which every refusal case is paired with.</summary>
    internal static PersonColumn Control => Granted[ControlColumn];

    /// <summary>The one person row every case in the table writes and reads.</summary>
    private static IQueryable<Person> Row(PlatformDbContext db, Guid personId) =>
        db.People.Where(row => row.Id == personId);

    /// <summary>The column's value as text, null-checked because <c>Convert.ToString</c> maps null to empty.</summary>
    /// <returns>The value, or <c>null</c> where the column holds SQL NULL.</returns>
    private static async Task<string?> TextOf<TValue>(
        IQueryable<TValue> column,
        CancellationToken cancellationToken)
    {
        var value = await column.SingleAsync(cancellationToken);

        return value is null ? null : Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    /// <param name="Write">Updates only this column, on the person row it is given.</param>
    /// <param name="Read">Reads it back, so a write is checked from outside the grant that ruled on it.</param>
    /// <param name="Marker">What <paramref name="Write"/> writes, as <paramref name="Read"/> returns it; <c>null</c> for SQL NULL.</param>
    internal sealed record PersonColumn(WritePersonColumn Write, ReadPersonColumn Read, string? Marker);
}
