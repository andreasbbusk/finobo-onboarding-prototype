using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Reads back what a stored calculator run's audit recorded.</summary>
internal static class CalculatorAudits
{
    /// <summary>The id and audited input of the person's newest run under one key.</summary>
    internal static async Task<(Guid RunId, string Input)> NewestAuditAsync(
        this PlatformDatabaseFixture database,
        Guid personId,
        string calculatorKey,
        CancellationToken cancellationToken)
    {
        var audit = await database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .AsNoTracking()
            .Where(run => run.PersonId == personId && run.CalculatorKey == calculatorKey)
            .OrderByDescending(run => run.CreatedAt)
            .Select(run => new { run.Id, run.CalculatorAudit!.Input })
            .FirstAsync(cancellationToken));

        return (audit.Id, audit.Input);
    }

    /// <summary>The property value, postcode and value source the person's newest run under one key took as input.</summary>
    internal static async Task<(decimal PropertyValue, int Postcode, string? ValueSource)> NewestPropertyInputAsync(
        this PlatformDatabaseFixture database,
        Guid personId,
        string calculatorKey,
        CancellationToken cancellationToken)
    {
        var (_, blob) = await database.NewestAuditAsync(personId, calculatorKey, cancellationToken);

        // Parsed rather than matched as a substring: jsonb hands the blob back with its keys reordered.
        using var input = JsonDocument.Parse(blob);
        var property = input.RootElement.GetProperty("property");

        return (
            property.GetProperty("value").GetDecimal(),
            property.GetProperty("postcode").GetInt32(),
            property.GetProperty("valueSource").GetString());
    }
}
