// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.PostgreSQL.Internal;
using GoldBull.PostgreSQL;

using NpgsqlTypes;

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>The store over the routines of the <c>dashboards</c> schema, which check the access themselves.</summary>
/// <param name="dataSource">The database.</param>
/// <param name="settings">The tenant and how much history is kept.</param>
internal sealed class PostgreSqlDashboardStore(NpgsqlDataSource dataSource, DashboardStoreRegistration settings) : IDashboardStore
{
	private const int REQUIRED_VERSION = 1;

	private const string CONFLICT_STATE = "DB001";
	private const string NOT_FOUND_STATE = "DB002";

	private const string LIST = "SELECT * FROM dashboards.fn_list_dashboards(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR)";
	private const string GET = "SELECT * FROM dashboards.fn_get_dashboard(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID)";
	private const string CREATE = "CALL dashboards.sp_create_dashboard(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_NAME, @P_DESCRIPTION, @P_DEFINITION, @P_SCHEMA_VERSION, NULL)";
	private const string UPDATE = "CALL dashboards.sp_update_dashboard(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID, @P_EXPECTED_VERSION, @P_NAME, @P_DESCRIPTION, @P_DEFINITION, @P_SCHEMA_VERSION, @P_KEEP_REVISIONS)";
	private const string DELETE = "CALL dashboards.sp_delete_dashboard(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID)";
	private const string LIST_SHARES = "SELECT * FROM dashboards.fn_list_dashboard_shares(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID)";
	private const string SET_SHARES = "CALL dashboards.sp_set_dashboard_shares(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID, @P_KINDS, @P_PRINCIPALS, @P_PERMISSIONS)";
	private const string SET_PREFERENCE = "CALL dashboards.sp_set_dashboard_preference(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID, @P_IS_FAVORITE, @P_IS_DEFAULT)";
	private const string LIST_REVISIONS = "SELECT * FROM dashboards.fn_list_dashboard_revisions(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID)";
	private const string GET_REVISION = "SELECT * FROM dashboards.fn_get_dashboard_revision(@P_TENANT, @P_USER_ISSUER, @P_USER_SUBJECT, @P_ROLES, @P_IS_ADMINISTRATOR, @P_ID, @P_VERSION)";

	/// <summary>Refuses a database whose schema is older than the store needs.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the schema is older.</exception>
	public async Task CheckAsync(CancellationToken cancellationToken = default)
	{
		(int version, PostgresException? missing) = await PostgreSqlSchema.ReadVersionAsync(dataSource, "dashboards", cancellationToken).ConfigureAwait(false);
		if (version < REQUIRED_VERSION)
		{
			throw new InvalidOperationException(
				PostgreSqlSchema.OutdatedMessage("dashboards", version, REQUIRED_VERSION, "dashboard store", settings.DataSourceServiceKey), missing);
		}
	}

	/// <inheritdoc />
	public Task<DashboardResult<IReadOnlyList<DashboardSummary>>> ListAsync(DashboardPrincipal principal, CancellationToken cancellationToken = default)
		=> QueryAsync<IReadOnlyList<DashboardSummary>>(LIST, principal, null, async (reader, token) =>
		{
			List<DashboardSummary> summaries = [];
			while (await reader.ReadAsync(token).ConfigureAwait(false))
			{
				summaries.Add(ReadSummary(reader));
			}

			return summaries;
		}, cancellationToken);

	/// <inheritdoc />
	public Task<DashboardResult<StoredDashboard>> GetAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> QueryAsync(GET, principal, command => Add(command, "P_ID", id), ReadDashboardAsync, cancellationToken);

	/// <inheritdoc />
	public Task<DashboardResult<StoredDashboard>> CreateAsync(DashboardPrincipal principal, DashboardContent content, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(content);

		return SaveAsync(principal, CREATE, command => AddContent(command, content), null, cancellationToken);
	}

	/// <inheritdoc />
	public Task<DashboardResult<StoredDashboard>> UpdateAsync(DashboardPrincipal principal, Guid id, long expectedVersion, DashboardContent content, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(content);

		return SaveAsync(principal, UPDATE, command =>
		{
			Add(command, "P_ID", id);
			_ = command.Parameters.AddWithValue("P_EXPECTED_VERSION", expectedVersion);
			_ = command.Parameters.AddWithValue("P_KEEP_REVISIONS", settings.KeptRevisions);
			AddContent(command, content);
		}, id, cancellationToken);
	}

	/// <inheritdoc />
	public Task<DashboardResult> DeleteAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> ExecuteAsync(DELETE, principal, command => Add(command, "P_ID", id), cancellationToken);

	/// <inheritdoc />
	public Task<DashboardResult<IReadOnlyList<DashboardShare>>> GetSharesAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> QueryAsync<IReadOnlyList<DashboardShare>>(LIST_SHARES, principal, command => Add(command, "P_ID", id), async (reader, token) =>
		{
			List<DashboardShare> shares = [];
			while (await reader.ReadAsync(token).ConfigureAwait(false))
			{
				shares.Add(new(
					Enum.Parse<DashboardPrincipalKind>(reader.GetString(0), ignoreCase: true),
					await reader.IsDBNullAsync(1, token).ConfigureAwait(false) ? null : reader.GetString(1),
					Enum.Parse<DashboardPermission>(reader.GetString(2), ignoreCase: true)));
			}

			return shares;
		}, cancellationToken);

	/// <inheritdoc />
	public Task<DashboardResult> SetSharesAsync(DashboardPrincipal principal, Guid id, IReadOnlyList<DashboardShare> shares, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(shares);

		return ExecuteAsync(SET_SHARES, principal, command =>
		{
			Add(command, "P_ID", id);
			AddTexts(command, "P_KINDS", [.. shares.Select(static share => Word(share.Kind))]);
			AddTexts(command, "P_PRINCIPALS", [.. shares.Select(static share => share.Principal)]);
			AddTexts(command, "P_PERMISSIONS", [.. shares.Select(static share => Word(share.Permission))]);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task<DashboardResult> SetPreferenceAsync(DashboardPrincipal principal, Guid id, DashboardPreference preference, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(preference);

		return ExecuteAsync(SET_PREFERENCE, principal, command =>
		{
			Add(command, "P_ID", id);
			_ = command.Parameters.AddWithValue("P_IS_FAVORITE", preference.IsFavorite);
			_ = command.Parameters.AddWithValue("P_IS_DEFAULT", preference.IsDefault);
		}, cancellationToken);
	}

	/// <inheritdoc />
	public Task<DashboardResult<IReadOnlyList<DashboardRevision>>> ListRevisionsAsync(DashboardPrincipal principal, Guid id, CancellationToken cancellationToken = default)
		=> QueryAsync<IReadOnlyList<DashboardRevision>>(LIST_REVISIONS, principal, command => Add(command, "P_ID", id), static async (reader, token) =>
		{
			List<DashboardRevision> revisions = [];
			while (await reader.ReadAsync(token).ConfigureAwait(false))
			{
				revisions.Add(new(reader.GetInt64(0), await reader.GetFieldValueAsync<DateTimeOffset>(1, token).ConfigureAwait(false), reader.GetString(2)));
			}

			return revisions;
		}, cancellationToken);

	/// <inheritdoc />
	public Task<DashboardResult<DashboardContent>> GetRevisionAsync(DashboardPrincipal principal, Guid id, long version, CancellationToken cancellationToken = default)
		=> QueryAsync<DashboardContent>(GET_REVISION, principal, command =>
		{
			Add(command, "P_ID", id);
			_ = command.Parameters.AddWithValue("P_VERSION", version);
		}, static async (reader, token) => await reader.ReadAsync(token).ConfigureAwait(false)
			? new DashboardContent(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3))
			: null, cancellationToken);

	private static async Task<StoredDashboard?> ReadDashboardAsync(NpgsqlDataReader reader, CancellationToken cancellationToken)
	{
		if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		DashboardSummary summary = ReadSummary(reader);

		return new(summary, new(summary.Name, summary.Description, reader.GetString(10), reader.GetInt32(11)));
	}

	private static DashboardSummary ReadSummary(NpgsqlDataReader reader) => new(
		reader.GetGuid(0),
		reader.GetString(1),
		reader.GetString(2),
		reader.GetInt64(3),
		reader.GetBoolean(4),
		Enum.Parse<DashboardPermission>(reader.GetString(5), ignoreCase: true),
		reader.GetBoolean(6),
		reader.GetBoolean(7),
		reader.GetFieldValue<DateTimeOffset>(8),
		reader.GetString(9));

	private static string Word(DashboardPrincipalKind kind) => kind switch
	{
		DashboardPrincipalKind.User => "user",
		DashboardPrincipalKind.Role => "role",
		DashboardPrincipalKind.Everyone => "everyone",
		_ => throw new ArgumentOutOfRangeException(nameof(kind)),
	};

	private static string Word(DashboardPermission permission) => permission switch
	{
		DashboardPermission.View => "view",
		DashboardPermission.Edit => "edit",
		_ => throw new ArgumentOutOfRangeException(nameof(permission)),
	};

	private static void Add(NpgsqlCommand command, string name, Guid value) => _ = command.Parameters.AddWithValue(name, value);

	private static void AddTexts(NpgsqlCommand command, string name, string?[] values)
		=> _ = command.Parameters.AddWithValue(name, NpgsqlDbType.Array | NpgsqlDbType.Text, values);

	private static void AddContent(NpgsqlCommand command, DashboardContent content)
	{
		_ = command.Parameters.AddWithValue("P_NAME", content.Name);
		_ = command.Parameters.AddWithValue("P_DESCRIPTION", content.Description);
		_ = command.Parameters.AddWithValue("P_DEFINITION", NpgsqlDbType.Jsonb, content.Definition);
		_ = command.Parameters.AddWithValue("P_SCHEMA_VERSION", content.SchemaVersion);
	}

	private void AddUser(NpgsqlCommand command, DashboardPrincipal principal)
	{
		_ = command.Parameters.AddWithValue("P_TENANT", settings.Tenant);
		_ = command.Parameters.AddWithValue("P_USER_ISSUER", principal.Issuer);
		_ = command.Parameters.AddWithValue("P_USER_SUBJECT", principal.Subject);
		AddTexts(command, "P_ROLES", [.. principal.Roles]);
		_ = command.Parameters.AddWithValue("P_IS_ADMINISTRATOR", principal.IsAdministrator);
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of this class.")]
	private async Task<DashboardResult<T>> QueryAsync<T>(
		string statement,
		DashboardPrincipal principal,
		Action<NpgsqlCommand>? addParameters,
		Func<NpgsqlDataReader, CancellationToken, Task<T?>> read,
		CancellationToken cancellationToken)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(principal);

		try
		{
			NpgsqlCommand command = dataSource.CreateCommand(statement);
			await using (command.ConfigureAwait(false))
			{
				AddUser(command, principal);
				addParameters?.Invoke(command);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					T? value = await read(reader, cancellationToken).ConfigureAwait(false);

					return value is null ? DashboardResult<T>.Failure(DashboardStatus.NotFound) : DashboardResult<T>.Ok(value);
				}
			}
		}
		catch (PostgresException exception) when (Refusal(exception) is { } refusal)
		{
			return DashboardResult<T>.Failure(refusal.Status, refusal.Errors);
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of this class.")]
	private async Task<DashboardResult> ExecuteAsync(string statement, DashboardPrincipal principal, Action<NpgsqlCommand> addParameters, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(principal);

		try
		{
			NpgsqlCommand command = dataSource.CreateCommand(statement);
			await using (command.ConfigureAwait(false))
			{
				AddUser(command, principal);
				addParameters(command);
				_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

				return DashboardResult.Ok();
			}
		}
		catch (PostgresException exception) when (Refusal(exception) is { } refusal)
		{
			return DashboardResult.Failure(refusal.Status, refusal.Errors);
		}
	}

	// The write and the read of what it wrote share one transaction, so the answer is the version just saved.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of this class.")]
	private async Task<DashboardResult<StoredDashboard>> SaveAsync(
		DashboardPrincipal principal,
		string statement,
		Action<NpgsqlCommand> addParameters,
		Guid? id,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(principal);

		try
		{
			NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
				await using (transaction.ConfigureAwait(false))
				{
					NpgsqlCommand write = new(statement, connection, transaction);
					await using (write.ConfigureAwait(false))
					{
						AddUser(write, principal);
						addParameters(write);
						object? created = await write.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
						id ??= (Guid)created!;
					}

					StoredDashboard? saved;
					NpgsqlCommand read = new(GET, connection, transaction);
					await using (read.ConfigureAwait(false))
					{
						AddUser(read, principal);
						Add(read, "P_ID", id.Value);
						NpgsqlDataReader reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
						await using (reader.ConfigureAwait(false))
						{
							saved = await ReadDashboardAsync(reader, cancellationToken).ConfigureAwait(false);
						}
					}

					await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

					return saved is null ? DashboardResult<StoredDashboard>.Failure(DashboardStatus.NotFound) : DashboardResult<StoredDashboard>.Ok(saved);
				}
			}
		}
		catch (PostgresException exception) when (Refusal(exception) is { } refusal)
		{
			return DashboardResult<StoredDashboard>.Failure(refusal.Status, refusal.Errors);
		}
	}

	// Anything else is a failure of the server or the deployment and is thrown to the caller.
	private static (DashboardStatus Status, string[] Errors)? Refusal(PostgresException exception) => exception.SqlState switch
	{
		CONFLICT_STATE => (DashboardStatus.Conflict, []),
		NOT_FOUND_STATE => (DashboardStatus.NotFound, []),
		PostgresErrorCodes.CheckViolation or PostgresErrorCodes.NotNullViolation => (DashboardStatus.Invalid, ["The dashboard breaks a limit of the database."]),
		['2', '2', ..] => (DashboardStatus.Invalid, ["The dashboard holds text the database cannot keep."]),
		_ => null,
	};
}
