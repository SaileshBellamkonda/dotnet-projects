// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.PostgreSQL;

/// <summary>
/// Reports whether a PostgreSQL database answers and holds a schema at a required version or above.
/// </summary>
/// <remarks>
/// <para>
/// The version comes from the function <c>get_version()</c> of the schema. A schema or a function that does not exist counts as
/// version 0. The data of a result holds <c>schema</c>, <c>version</c> and <c>required</c>; neither the data nor the
/// description names the server or holds the connection string. The exception of a database that cannot be reached is
/// attached as <see cref="HealthCheckResult.Exception"/> and can name the server.
/// </para>
/// </remarks>
public sealed partial class PostgreSqlSchemaHealthCheck : IHealthCheck
{
	private readonly NpgsqlDataSource _dataSource;
	private readonly string _schema;
	private readonly int _requiredVersion;

	/// <summary>
	/// Initializes a new instance of the <see cref="PostgreSqlSchemaHealthCheck"/> class.
	/// </summary>
	/// <param name="dataSource">The database to ask.</param>
	/// <param name="schema">The schema, a lower-case identifier of letters, digits and underscores.</param>
	/// <param name="requiredVersion">The lowest version that is healthy.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> or <paramref name="schema"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> is not such an identifier.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="requiredVersion"/> is zero or negative.</exception>
	public PostgreSqlSchemaHealthCheck(NpgsqlDataSource dataSource, string schema, int requiredVersion)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ArgumentNullException.ThrowIfNull(schema);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requiredVersion);

		// The name goes into the statement as it is, so only a plain identifier is accepted.
		if (!SchemaName().IsMatch(schema))
		{
			throw new ArgumentException("A schema name holds lower-case letters, digits and underscores and does not start with a digit.", nameof(schema));
		}

		_dataSource = dataSource;
		_schema = schema;
		_requiredVersion = requiredVersion;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, the database is not healthy.")]
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		int version;
		try
		{
			// Npgsql does not observe the token while a connection handshake is pending; WaitAsync does.
			version = await ReadVersionAsync(cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.UndefinedFunction or PostgresErrorCodes.InvalidSchemaName)
		{
			version = 0;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			return new HealthCheckResult(context.Registration.FailureStatus, "The database cannot be asked for the version of the schema.", exception, Data(version: null));
		}

		return version >= _requiredVersion
			? HealthCheckResult.Healthy("The schema is at the required version.", Data(version))
			: new HealthCheckResult(context.Registration.FailureStatus, "The schema is older than required, or missing.", data: Data(version));
	}

	[GeneratedRegex(@"^[a-z_][a-z0-9_]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SchemaName();

	private Dictionary<string, object> Data(int? version)
	{
		Dictionary<string, object> data = new(StringComparer.Ordinal) { ["schema"] = _schema, ["required"] = _requiredVersion };

		if (version is { } known)
		{
			data["version"] = known;
		}

		return data;
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The constructor accepts a plain identifier only.")]
	private async Task<int> ReadVersionAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = _dataSource.CreateCommand($"SELECT {_schema}.get_version()");
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is int version ? version : 0;
		}
	}
}
