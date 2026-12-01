using Npgsql;
using NpgsqlTypes;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>Builds the <see cref="NpgsqlParameter"/> values the RPC wrappers bind.</summary>
internal static class RpcParameter
{
    /// <summary>A <c>uuid</c> argument.</summary>
    internal static NpgsqlParameter Uuid(string name, Guid? value) =>
        Create(name, NpgsqlDbType.Uuid, value);

    /// <summary>A <c>text</c> argument.</summary>
    internal static NpgsqlParameter Text(string name, string? value) =>
        Create(name, NpgsqlDbType.Text, value);

    /// <summary>A <c>jsonb</c> argument.</summary>
    internal static NpgsqlParameter Jsonb(string name, string? value) =>
        Create(name, NpgsqlDbType.Jsonb, value);

    /// <summary>A <c>numeric</c> argument.</summary>
    internal static NpgsqlParameter Numeric(string name, decimal? value) =>
        Create(name, NpgsqlDbType.Numeric, value);

    /// <summary>An <c>integer</c> argument.</summary>
    internal static NpgsqlParameter Integer(string name, int value) =>
        Create(name, NpgsqlDbType.Integer, value);

    /// <summary>A <c>boolean</c> argument.</summary>
    internal static NpgsqlParameter Boolean(string name, bool value) =>
        Create(name, NpgsqlDbType.Boolean, value);

    // In UTC: Npgsql refuses a timestamptz with any other offset.
    /// <summary>A <c>timestamptz</c> argument.</summary>
    internal static NpgsqlParameter TimestampTz(string name, DateTimeOffset? value) =>
        Create(name, NpgsqlDbType.TimestampTz, value?.ToUniversalTime());

    // The Postgres type is always stated. Several of these functions take defaulted
    // arguments, and an untyped NULL leaves Postgres unable to resolve which argument
    // type was meant — a resolution failure rather than a wrong result. It is also what
    // keeps a jsonb argument from being sent as text.
    private static NpgsqlParameter Create(string name, NpgsqlDbType type, object? value) =>
        new(name, type) { Value = value ?? DBNull.Value };
}
