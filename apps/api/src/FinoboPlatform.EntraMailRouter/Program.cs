namespace FinoboPlatform.EntraMailRouter;

/// <summary>The router's entry point.</summary>
// A namespaced Main rather than top-level statements: the contract tests reference this assembly and
// the platform API, and two global Program types would be ambiguous there.
internal static class Program
{
    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddEntraMailRouter();

        var app = builder.Build();
        app.UseEntraMailRouter();
        app.Run();
    }
}
