// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace GoldBull.PostgreSQL;

/// <summary>
/// Reads the version of a database schema, and words the error for one that is too old.
/// </summary>
/// <remarks>
/// The version comes from the function <c>get_version()</c> of the schema. A schema or a function that does not exist counts as
/// version 0. A schema name is a lower-case identifier of letters, digits and underscores that does not start with a digit,
/// because it goes into the statement as it is.
/// </remarks>
public static partial class PostgreSqlSchema
{
	/// <summary>Reads the version of a schema over a data source.</summary>
	/// <param name="dataSource">The database to ask.</param>
	/// <param name="schema">The schema.</param>
	/// <param name="cancellationToken">Cancels the read, also while a connection is still being opened.</param>
	/// <returns>The version, and the error of the server when the schema or its version function does not exist.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> or <paramref name="schema"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> is not a plain identifier.</exception>
	/// <exception cref="NpgsqlException">Thrown when the database cannot be asked.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static Task<(int Version, PostgresException? Missing)> ReadVersionAsync(NpgsqlDataSource dataSource, string schema, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ThrowIfNotSchemaName(schema);

		// Npgsql does not observe the token while a connection handshake is pending; WaitAsync does. It stays outside the read,
		// so that the command of an abandoned read is disposed only when the read ends.
		return ReadAsync(dataSource.CreateCommand(Statement(schema)), cancellationToken).WaitAsync(cancellationToken);
	}

	/// <summary>Reads the version of a schema over an open connection.</summary>
	/// <param name="connection">The open connection to ask on.</param>
	/// <param name="schema">The schema.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The version, and the error of the server when the schema or its version function does not exist.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> or <paramref name="schema"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> is not a plain identifier.</exception>
	/// <exception cref="NpgsqlException">Thrown when the database cannot be asked.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public static Task<(int Version, PostgresException? Missing)> ReadVersionAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ThrowIfNotSchemaName(schema);

		return ReadAsync(Command(connection, Statement(schema)), cancellationToken);
	}

	/// <summary>Words the error for a schema that is older than a component needs, and names the scripts to run.</summary>
	/// <param name="schema">The schema, which is also the folder of its scripts under <c>database/postgresql</c>.</param>
	/// <param name="version">The version the database reports.</param>
	/// <param name="requiredVersion">The lowest version the component works with.</param>
	/// <param name="storeName">What needs the schema, such as <c>log store</c>.</param>
	/// <param name="dataSourceServiceKey">The service key of the data source, or <see langword="null"/> for the default one.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="schema"/> or <paramref name="storeName"/> is <see langword="null"/>.</exception>
	public static string OutdatedMessage(string schema, int version, int requiredVersion, string storeName, string? dataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(schema);
		ArgumentNullException.ThrowIfNull(storeName);

		string database = dataSourceServiceKey is null ? "the PostgreSQL database" : $"the PostgreSQL database of the data source '{dataSourceServiceKey}'";
		return string.Create(
			System.Globalization.CultureInfo.InvariantCulture,
			$"The '{schema}' schema of {database} is at version {version}; the {storeName} requires version {requiredVersion}. Run the scripts of database/postgresql/core and then of database/postgresql/{schema} that are numbered above the version each schema reports (every script where it reports none), in number order, as docs/guide/database-setup.md says.");
	}

	/// <summary>Refuses a schema name that is not a plain identifier.</summary>
	/// <param name="schema">The name to check.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="schema"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> is not such an identifier.</exception>
	internal static void ThrowIfNotSchemaName(string schema)
	{
		ArgumentNullException.ThrowIfNull(schema);

		if (!SchemaName().IsMatch(schema))
		{
			throw new ArgumentException("A schema name holds lower-case letters, digits and underscores and does not start with a digit.", nameof(schema));
		}
	}

	[GeneratedRegex(@"^[a-z_][a-z0-9_]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SchemaName();

	private static string Statement(string schema) => $"SELECT {schema}.get_version()";

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statement holds a checked plain identifier only.")]
	private static NpgsqlCommand Command(NpgsqlConnection connection, string statement) => new(statement, connection);

	private static async Task<(int Version, PostgresException? Missing)> ReadAsync(NpgsqlCommand command, CancellationToken cancellationToken)
	{
		await using (command.ConfigureAwait(false))
		{
			try
			{
				object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				return (value is int version ? version : 0, null);
			}
			catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.UndefinedFunction or PostgresErrorCodes.InvalidSchemaName)
			{
				// An older schema has no version function, or does not exist at all.
				return (0, exception);
			}
		}
	}
}
