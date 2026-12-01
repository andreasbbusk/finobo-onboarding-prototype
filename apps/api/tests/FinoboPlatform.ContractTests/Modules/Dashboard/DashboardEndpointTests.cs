using System.Net;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Loans;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Dashboard;

/// <summary><c>GET /dashboard</c> as a client sees it: its figures, its credential and its three edge cases.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class DashboardEndpointTests
{
    /// <summary>
    /// The whole body, byte for byte: bare numbers and the timestamp's <c>Z</c> do not survive a walk
    /// over parsed values. The arithmetic follows from <see cref="ScriptedLoanRepository.StoredLoans"/>
    /// and <see cref="ScriptedDashboardRepository.Stored"/>.
    /// </summary>
    private const string StoredBody =
        """{"stats":{"total_debt":1550000,"avg_interest_rate":3.9838709677419354838709677419,"property_value":3100000,"ltv":0.5},"loans":[{"id":"5f0f6b18-1a2c-4f47-9c1e-0b2d7a3e9c41","category":"realkredit","remaining_debt":1250000,"interest_rate":3.5,"rate_type":"variabel","remaining_term_years":20,"refinancing_date":"2027-01-01"},{"id":"c1c8b0a4-6d3e-4a2b-8f55-9e7d4c1a2b33","category":"banklaan","remaining_debt":300000,"interest_rate":6,"rate_type":"fast","remaining_term_years":8,"refinancing_date":null}],"goals":[{"id":"9a4d2f61-7c58-4b0e-8d13-6f2a5b8c4d07","kind":"renovation"}],"valuations":[{"created_at":"2026-06-15T09:00:00Z","value":3000000,"source":"avm"},{"created_at":"2026-08-15T09:00:00Z","value":3100000,"source":"avm"}]}""";

    /// <summary>What a caller with a person row and nothing recorded is answered.</summary>
    private const string EmptyBody =
        """{"stats":{"total_debt":null,"avg_interest_rate":null,"property_value":null,"ltv":null},"loans":[],"goals":[],"valuations":[]}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_the_callers_own_figures_as_numbers()
    {
        await using var host = await DashboardApiHost.StartAsync();

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var body = await TextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(StoredBody, body);
    }

    [Fact]
    public async Task Carries_no_formatting_of_its_own()
    {
        await using var host = await DashboardApiHost.StartAsync();

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var body = await TextAsync(response);

        Assert.DoesNotContain("kr.", body, StringComparison.Ordinal);
        Assert.DoesNotContain("%", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"1550000\"", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("advisory_cases")]
    [InlineData("changePct")]
    [InlineData("change_pct")]
    [InlineData("savings")]
    [InlineData("monthly_payment")]
    [InlineData("free_equity")]
    [InlineData("debt_reduction")]
    [InlineData("timeSeries")]
    public async Task Answers_with_no_field_that_has_no_source(string dropped)
    {
        await using var host = await DashboardApiHost.StartAsync();

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var body = await TextAsync(response);

        Assert.DoesNotContain($"\"{dropped}\"", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Answers_the_loans_the_repository_holds_and_the_debt_they_sum_to()
    {
        await using var host = await DashboardApiHost.StartAsync();
        host.LoanRepository.Loans = [ScriptedLoanRepository.StoredLoans[0]];

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var body = await TextAsync(response);

        Assert.Contains("\"remaining_debt\":1250000,", body, StringComparison.Ordinal);
        Assert.Contains("\"total_debt\":1250000,", body, StringComparison.Ordinal);
        Assert.DoesNotContain("c1c8b0a4-6d3e-4a2b-8f55-9e7d4c1a2b33", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_person_with_nothing_recorded_gets_an_empty_answer_rather_than_a_failure()
    {
        await using var host = await DashboardApiHost.StartAsync();
        host.DashboardRepository.GoalsAndValuations = ScriptedDashboardRepository.Nothing;
        host.LoanRepository.Loans = [];

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var body = await TextAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(EmptyBody, body);
    }

    [Fact]
    public async Task A_caller_with_no_person_row_is_sent_back_to_onboarding()
    {
        await using var host = await DashboardApiHost.StartAsync();
        host.DashboardRepository.GoalsAndValuations = null;

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", envelope.Code);
        Assert.Equal(AuthMessages.PersonNotFound, envelope.Message);
    }

    [Fact]
    public async Task A_refused_read_is_a_server_error_rather_than_the_onboarding_404()
    {
        await using var host = await DashboardApiHost.StartAsync();
        host.DashboardRepository.Failure = new InternalErrorException(DashboardMessages.ReadFailed);

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("internal_error", envelope.Code);
        Assert.Equal(DashboardMessages.ReadFailed, envelope.Message);
    }

    [Fact]
    public async Task A_refused_loan_read_is_a_server_error_rather_than_an_empty_breakdown()
    {
        await using var host = await DashboardApiHost.StartAsync();
        host.LoanRepository.Failure = new InternalErrorException(LoanMessages.ReadFailed);

        using var response = await SendAsync(host, DashboardApiHost.Authenticated());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("internal_error", envelope.Code);
        Assert.Equal(LoanMessages.ReadFailed, envelope.Message);
    }

    [Fact]
    public async Task An_anonymous_caller_is_refused_before_the_read()
    {
        await using var host = await DashboardApiHost.StartAsync();

        using var response = await SendAsync(host, DashboardApiHost.Anonymous());
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", envelope.Code);
        Assert.Equal(UnauthorizedException.DefaultMessage, envelope.Message);
    }

    private static async Task<HttpResponseMessage> SendAsync(DashboardApiHost host, HttpRequestMessage request)
    {
        using (request)
        {
            return await host.Client.SendAsync(request, Cancellation);
        }
    }

    /// <summary>
    /// The response as text: escaping, number formatting and the <c>Z</c> vanish once
    /// <see cref="JsonDocument"/> has parsed it.
    /// </summary>
    private static async Task<string> TextAsync(HttpResponseMessage response) =>
        Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Cancellation));
}
