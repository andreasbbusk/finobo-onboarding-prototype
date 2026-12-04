using Microsoft.Data.Sqlite;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Seed;

/// <summary>A read-only DAR and BBR snapshot on disk.</summary>
internal sealed class SnapshotAddressCatalog(string path) : IDisposable
{
    private readonly Lock _readLock = new();
    private readonly Lazy<SqliteConnection> _connection = new(() => Open(path));

    internal sealed record Address(string Slug, string Label);

    internal sealed record Property(string Label, string? Type, int? Area, int? ConstructionYear, int? PricePerSquareMetre, bool Rented);

    internal IReadOnlyList<Address> Search(string query, int limit)
    {
        var words = query.ToLowerInvariant().Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries);
        var typed = string.Join(' ', words);
        if (typed.Length < 3)
        {
            return [];
        }

        lock (_readLock)
        {
            using var command = _connection.Value.CreateCommand();
            command.CommandText = """
                SELECT address.slug, address.label
                FROM address_search
                JOIN address ON address.rowid = address_search.rowid
                WHERE address_search.normalized LIKE $pattern
                ORDER BY address_search.rowid
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            var pattern = command.Parameters.AddWithValue("$pattern", "%" + typed + "%");
            var results = ReadSuggestions(command);

            // A postcode typed after the house number can skip the floor, door or locality in the register label.
            if (results.Count == 0 && words.Length > 2 && words.Any(word => word.Length >= 3))
            {
                pattern.Value = "%" + string.Join(" %", words) + "%";
                results = ReadSuggestions(command);
            }

            return results;
        }
    }

    internal Property? Find(string slug)
    {
        lock (_readLock)
        {
            using var command = _connection.Value.CreateCommand();
            command.CommandText = """
                SELECT label, type, area, year, price_per_m2, rented
                FROM address
                WHERE slug = $slug
                """;
            command.Parameters.AddWithValue("$slug", slug);
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? new Property(reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    NullableInt(reader, 2), NullableInt(reader, 3), NullableInt(reader, 4), reader.GetBoolean(5))
                : null;
        }
    }

    private static List<Address> ReadSuggestions(SqliteCommand command)
    {
        using var rows = command.ExecuteReader();
        var results = new List<Address>();
        while (rows.Read())
        {
            results.Add(new Address(rows.GetString(0), rows.GetString(1)));
        }

        return results;
    }

    private static int? NullableInt(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);

    public void Dispose()
    {
        lock (_readLock)
        {
            if (_connection.IsValueCreated)
            {
                _connection.Value.Dispose();
            }
        }
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA cache_size = -8192; PRAGMA mmap_size = 0;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
