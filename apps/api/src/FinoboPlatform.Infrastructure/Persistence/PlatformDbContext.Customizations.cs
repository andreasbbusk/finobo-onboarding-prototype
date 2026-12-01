using System.Diagnostics.CodeAnalysis;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>
/// The hand-written half of the scaffolded context: <c>PlatformDbContext.cs</c> and <c>Entities/</c>
/// are generated and never edited. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
public partial class PlatformDbContext
{
    [SuppressMessage(
        "Performance",
        "CA1822:Mark members as static",
        Justification = "The generated context declares this hook as an instance method; the implementation cannot change its signature.")]
    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        // A set_updated_at trigger the scaffold cannot see sets updated_at on all three tables. Marked
        // store-generated so EF never sends it: on person it is outside the UPDATE grant, so a 42501.
        modelBuilder.Entity<Person>()
            .Property(person => person.UpdatedAt)
            .ValueGeneratedOnAddOrUpdate();

        modelBuilder.Entity<Loan>()
            .Property(loan => loan.UpdatedAt)
            .ValueGeneratedOnAddOrUpdate();

        modelBuilder.Entity<Property>()
            .Property(property => property.UpdatedAt)
            .ValueGeneratedOnAddOrUpdate();
    }
}
