namespace FinoboPlatform.ContractTests.Support;

/// <summary>The live TypeScript files the C# constants are compared against; a copied fixture could drift.</summary>
internal static class RepositorySources
{
    /// <summary>Header names shared with <c>apps/web</c>.</summary>
    internal const string SharedHeaders = "packages/api-contracts/shared/headers.ts";

    /// <summary>The error codes <c>apps/web</c> branches on.</summary>
    internal const string ApiErrorCodes = "packages/api-contracts/shared/errors.ts";

    /// <summary>The committed OpenAPI document — the build artifact the generators read.</summary>
    internal const string OpenApiDocument = "apps/api/openapi.json";

    /// <summary>The onboarding proof cookie names <c>apps/web</c> writes.</summary>
    internal const string OnboardingCookies = "packages/api-contracts/shared/onboarding-cookies.ts";

    /// <summary>The Danish phone format, enforced by this API and by the web forms alike.</summary>
    internal const string DanishPhone = "packages/api-contracts/shared/phone.ts";

    /// <summary>The inputs the TypeScript suite pins that format against.</summary>
    internal const string DanishPhoneCases = "packages/api-contracts/shared/phone.test.ts";

    /// <summary>The client's mirror of the tenant's password rule (D155).</summary>
    internal const string PasswordPolicy = "packages/api-contracts/shared/password.ts";

    /// <summary>
    /// The committed copy of Zod's email expression, because the <c>dotnet</c> CI job runs no
    /// <c>pnpm install</c>, so a test reading <c>node_modules</c> fails there.
    /// </summary>
    internal const string ZodEmailPattern = "packages/api-contracts/shared/email.test.ts";

    /// <summary>The same rule on the client side, as an overlay over the generated schema.</summary>
    internal const string ContractOverlays = "packages/api-contracts/overlays/index.ts";

    /// <summary>The per-category loan limits, generated from the document.</summary>
    internal const string GeneratedLoanLimits = "packages/api-contracts/generated/loan-limits.ts";

    /// <summary>
    /// The proof chain's vectors, minted by <c>node:crypto</c> and never recomputed (see
    /// <c>OnboardingProofVectorTests</c>), in <c>packages/api-contracts</c> so both runtimes reach them.
    /// </summary>
    internal const string OnboardingProofVectors =
        "packages/api-contracts/shared/onboarding-proof.vectors.json";

    /// <summary>The API's tracked settings, which carry the calculator's market and zone settings.</summary>
    internal const string ApiSettings = "apps/api/src/FinoboPlatform.Api/appsettings.json";

    /// <summary>The Bruno collection's manifest; the collection is the folder it sits in.</summary>
    internal const string BrunoManifest = "apps/api/bruno/bruno.json";

    /// <summary>The text of a repository-relative source file.</summary>
    internal static string Read(string repositoryRelativePath) =>
        File.ReadAllText(Locate(repositoryRelativePath));

    /// <summary>The absolute path of the folder holding a repository-relative source file.</summary>
    internal static string DirectoryOf(string repositoryRelativePath) =>
        Path.GetDirectoryName(Locate(repositoryRelativePath))!;

    private static string Locate(string repositoryRelativePath)
    {
        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        while (candidate is not null)
        {
            var wanted = Path.Combine(candidate.FullName, repositoryRelativePath);
            if (File.Exists(wanted))
            {
                return wanted;
            }

            candidate = candidate.Parent;
        }

        throw new FileNotFoundException(
            $"No '{repositoryRelativePath}' above '{AppContext.BaseDirectory}'. " +
            "These tests have to run from inside the repository.");
    }
}
