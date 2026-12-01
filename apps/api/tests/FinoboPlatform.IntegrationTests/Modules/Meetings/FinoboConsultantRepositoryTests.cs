using System.Globalization;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Meetings;

/// <summary>The consultants in <c>platform.finobo_consultant</c>, as the consultant sync saves them and the HubSpot upload and the meeting link read them, through the API's role.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class FinoboConsultantRepositoryTests(PlatformDatabaseFixture database)
{
    private const string OwnerId = "34017316";

    private const string Photo = "data:image/jpeg;base64,cGhvdG8=";

    private const string NewPhoto = "data:image/png;base64,bmV3";

    private static readonly DateOnly Today = new(2026, 11, 6);

    /// <summary>The running test's token.</summary>
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_consultant_never_saved_has_no_owner_id()
    {
        Assert.Null(await FindOwnerIdAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_new_member_is_inserted_with_their_mail_names_and_start_but_no_owner_id_until_one_is_saved()
    {
        var member = Member();

        var ownerIdOnInsert = await SaveAsync(member, Today);
        await SaveOwnerIdAsync(member.Id, OwnerId);

        Assert.Null(ownerIdOnInsert);
        Assert.Equal(OwnerId, await FindOwnerIdAsync(member.Id));
        Assert.Equal(new Row(member.Email!, "Louise", "Berg", Today, null), await RowAsync(member.Id));
    }

    // A person sets the dates, so the sync's later saves leave them.
    [Fact]
    public async Task A_saved_member_gets_their_new_names_and_keeps_their_owner_id_and_both_dates()
    {
        var member = Member();
        await SaveAsync(member, activeFrom: null);
        await SaveOwnerIdAsync(member.Id, OwnerId);
        await database.AsDefinerAsync($"update platform.finobo_consultant set active_from = '2026-12-01', inactive_from = '2027-01-01' where id = '{member.Id}'");

        var ownerId = await SaveAsync(member with { FirstName = "Lou", LastName = "" }, Today);

        Assert.Equal(OwnerId, ownerId);
        Assert.Equal(new Row(member.Email!, "Lou", null, new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 1)), await RowAsync(member.Id));
    }

    // HubSpot finds the owner by mail regardless of case, so only a new mail is looked up again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_new_mail_clears_the_owner_id_and_a_change_of_case_keeps_it(bool caseOnly)
    {
        var member = Member();
        await SaveAsync(member, activeFrom: null);
        await SaveOwnerIdAsync(member.Id, OwnerId);

        var mail = caseOnly ? member.Email!.ToUpperInvariant() : $"louise.hansen-{member.Id:N}@finobo.dk";
        var ownerId = await SaveAsync(member with { Email = mail }, activeFrom: null);

        Assert.Equal(caseOnly ? OwnerId : null, ownerId);
        Assert.Equal(ownerId, await FindOwnerIdAsync(member.Id));
    }

    [Fact]
    public async Task A_save_with_a_start_fills_an_empty_one_and_a_save_without_leaves_it_empty()
    {
        var member = Member();

        await SaveAsync(member, activeFrom: null);
        var unactivated = await RowAsync(member.Id);
        await SaveAsync(member, Today);

        Assert.Null(unactivated!.ActiveFrom);
        Assert.Equal(Today, (await RowAsync(member.Id))!.ActiveFrom);
    }

    // A start on or after the end breaks the dates check, which would stop the sync's run before the later members.
    [Theory]
    [InlineData("2026-11-05", false)]
    [InlineData("2026-11-06", false)]
    [InlineData("2026-11-07", true)]
    public async Task A_save_with_a_start_fills_an_empty_one_only_where_the_end_is_after_it(string end, bool filled)
    {
        var member = Member();
        await SaveAsync(member, activeFrom: null);
        await database.AsDefinerAsync($"update platform.finobo_consultant set inactive_from = '{end}' where id = '{member.Id}'");

        await SaveAsync(member, Today);

        var row = await RowAsync(member.Id);
        Assert.Equal((filled ? Today : null, DateOnly.Parse(end, CultureInfo.InvariantCulture)), (row!.ActiveFrom, row.InactiveFrom));
    }

    // Nothing deletes a row, so a member who leaves the group keeps theirs.
    [Fact]
    public async Task Saving_a_member_leaves_every_other_consultants_row()
    {
        var formerMember = Member();
        await SaveAsync(formerMember, Today);

        await SaveAsync(Member(), Today);

        Assert.NotNull(await RowAsync(formerMember.Id));
    }

    [Fact]
    public async Task An_end_on_or_before_the_start_is_refused()
    {
        var member = Member();
        await SaveAsync(member, Today);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            database.AsDefinerAsync($"update platform.finobo_consultant set inactive_from = active_from where id = '{member.Id}'"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refusal.SqlState);
    }

    // A consultant left out of the read is one no longer in the group, whose row must change nothing.
    [Fact]
    public async Task The_bookable_dates_are_those_of_the_complete_rows_asked_about()
    {
        var ending = await SaveCompleteAsync();
        var open = await SaveCompleteAsync();
        await SaveCompleteAsync();
        await database.AsDefinerAsync($"update platform.finobo_consultant set inactive_from = '2027-01-01' where id = '{ending.Id}'");

        var dates = await BookableDatesAsync(ending.Id, open.Id);

        Assert.Equal(
            new HashSet<MeetingConsultantDates> { new(ending.Id, Today, new DateOnly(2027, 1, 1)), new(open.Id, Today, null) },
            dates.ToHashSet());
    }

    // A person may clear a text column with '' instead of null.
    [Theory]
    [InlineData("first_name", "null")]
    [InlineData("first_name", "''")]
    [InlineData("last_name", "null")]
    [InlineData("last_name", "''")]
    [InlineData("hubspot_owner_id", "null")]
    [InlineData("hubspot_owner_id", "''")]
    [InlineData("active_from", "null")]
    public async Task A_row_missing_a_column_has_no_bookable_dates(string column, string emptyValue)
    {
        var member = await SaveCompleteAsync();
        await database.AsDefinerAsync($"update platform.finobo_consultant set {column} = {emptyValue} where id = '{member.Id}'");

        Assert.Empty(await BookableDatesAsync(member.Id));
    }

    // Read as an owner id, '' would be written to HubSpot and refused, and the sync would never look the owner up again.
    [Fact]
    public async Task An_owner_id_cleared_with_an_empty_string_reads_as_none_to_the_upload_and_the_sync()
    {
        var member = await SaveCompleteAsync();
        await database.AsDefinerAsync($"update platform.finobo_consultant set hubspot_owner_id = '' where id = '{member.Id}'");

        Assert.Equal((null, null), (await FindOwnerIdAsync(member.Id), await SaveAsync(member, Today)));
    }

    [Fact]
    public async Task A_consultants_first_name_and_photo_are_read_from_their_row()
    {
        var member = Member();
        await SaveAsync(member, Today);
        await SavePhotoAsync(member.Id, Photo);

        Assert.Equal(new MeetingConsultant(member.Id, "Louise", Photo: Photo), await FindConsultantAsync(member.Id));
    }

    // A booking answers a consultant without a first name as none, and a person may clear it with ''.
    [Theory]
    [InlineData("null")]
    [InlineData("''")]
    public async Task A_consultant_without_a_row_or_a_first_name_is_none(string emptyValue)
    {
        var member = Member();
        await SaveAsync(member, Today);
        await database.AsDefinerAsync($"update platform.finobo_consultant set first_name = {emptyValue} where id = '{member.Id}'");

        Assert.Equal((null, null), (await FindConsultantAsync(Guid.NewGuid()), await FindConsultantAsync(member.Id)));
    }

    // The sync saves every member's photo each run, so an unchanged one costs no write; xmin moves only on a write.
    [Fact]
    public async Task A_photo_is_written_only_where_it_differs_from_the_stored_one_none_included_and_only_to_its_consultant()
    {
        var member = Member();
        var otherMember = Member();
        await SaveAsync(member, Today);
        await SaveAsync(otherMember, Today);
        var inserted = await PhotoVersionAsync(member.Id);
        var otherInserted = await PhotoVersionAsync(otherMember.Id);

        var stored = await SavedPhotoAsync(member.Id, Photo);
        var unchanged = await SavedPhotoAsync(member.Id, Photo);
        var replaced = await SavedPhotoAsync(member.Id, NewPhoto);
        var cleared = await SavedPhotoAsync(member.Id, null);
        var stillCleared = await SavedPhotoAsync(member.Id, null);

        Assert.Equal([null, Photo, Photo, NewPhoto, null, null], [inserted.Photo, stored.Photo, unchanged.Photo, replaced.Photo, cleared.Photo, stillCleared.Photo]);
        Assert.Equal(
            (true, false, true, true, false),
            (inserted.Version != stored.Version, stored.Version != unchanged.Version, unchanged.Version != replaced.Version,
                replaced.Version != cleared.Version, cleared.Version != stillCleared.Version));
        Assert.Equal(otherInserted, await PhotoVersionAsync(otherMember.Id));
    }

    /// <summary>A member saved with names, an owner id and a start of <see cref="Today"/>.</summary>
    private async Task<MeetingConsultant> SaveCompleteAsync()
    {
        var member = Member();
        await SaveAsync(member, Today);
        await SaveOwnerIdAsync(member.Id, OwnerId);

        return member;
    }

    private Task<IReadOnlyList<MeetingConsultantDates>> BookableDatesAsync(params Guid[] ids) =>
        database.InScopeAsync<IFinoboConsultantRepository, IReadOnlyList<MeetingConsultantDates>>(
            repository => repository.ListBookableDatesAsync(ids, Cancellation));

    /// <summary>A member with a mail of their own, so tests sharing the database never meet.</summary>
    private static MeetingConsultant Member()
    {
        var id = Guid.NewGuid();

        return new MeetingConsultant(id, "Louise", $"louise-{id:N}@finobo.dk", LastName: "Berg");
    }

    private Task<string?> FindOwnerIdAsync(Guid id) =>
        database.InScopeAsync<IFinoboConsultantRepository, string?>(repository => repository.FindOwnerIdAsync(id, Cancellation));

    private Task<string?> SaveAsync(MeetingConsultant member, DateOnly? activeFrom) =>
        database.InScopeAsync<IFinoboConsultantRepository, string?>(repository => repository.SaveMemberAsync(member, activeFrom, Cancellation));

    private Task<MeetingConsultant?> FindConsultantAsync(Guid id) =>
        database.InScopeAsync<IFinoboConsultantRepository, MeetingConsultant?>(repository => repository.FindConsultantAsync(id, Cancellation));

    private Task SavePhotoAsync(Guid id, string? photo) =>
        database.InScopeAsync<IFinoboConsultantRepository>(repository => repository.SavePhotoAsync(id, photo, Cancellation));

    private async Task<PhotoVersion> SavedPhotoAsync(Guid id, string? photo)
    {
        await SavePhotoAsync(id, photo);

        return await PhotoVersionAsync(id);
    }

    /// <summary>The row's photo and the transaction that last wrote it.</summary>
    private Task<PhotoVersion> PhotoVersionAsync(Guid id) =>
        database.QueryAsServiceRole(services => services.Context().Database
            .SqlQuery<PhotoVersion>($"""select photo as "Photo", xmin::text::bigint as "Version" from platform.finobo_consultant where id = {id}""")
            .SingleAsync(Cancellation));

    private Task SaveOwnerIdAsync(Guid id, string ownerId) =>
        database.InScopeAsync<IFinoboConsultantRepository>(repository => repository.SaveOwnerIdAsync(id, ownerId, Cancellation));

    /// <summary>The row's columns the repository does not read back; null where there is no row.</summary>
    private Task<Row?> RowAsync(Guid id) =>
        database.QueryAsServiceRole(services => services.Context().FinoboConsultants
            .Where(row => row.Id == id)
            .Select(row => new Row(row.Email, row.FirstName, row.LastName, row.ActiveFrom, row.InactiveFrom))
            .SingleOrDefaultAsync(Cancellation));

    /// <summary>A consultant's row as a person reads it.</summary>
    private sealed record Row(string Email, string? FirstName, string? LastName, DateOnly? ActiveFrom, DateOnly? InactiveFrom);

    /// <summary>A row's photo and its xmin, the transaction that last wrote the row.</summary>
    private sealed record PhotoVersion(string? Photo, long Version);
}
