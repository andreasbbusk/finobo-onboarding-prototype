using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;

namespace FinoboPlatform.Api.Modules.Person;

/// <summary>Registers what the person endpoints resolve.</summary>
internal static class PersonModuleStartup
{
    /// <summary>Registers the person service.</summary>
    internal static void AddPersonModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // A factory: ValidateOnBuild would demand IPersonRepository, which exists only with a connection
        // string. See docs/api/reference/cross-cutting.md.
        builder.Services.AddScoped(
            scope => new PersonService(scope.GetRequiredService<IPersonRepository>()));
    }
}
