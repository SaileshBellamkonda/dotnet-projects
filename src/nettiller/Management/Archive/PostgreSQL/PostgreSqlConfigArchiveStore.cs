// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// Keeps the versions of device configurations in PostgreSQL, so that several worker processes share one archive.
/// </summary>
/// <remarks>
/// <para>
/// The database needs the scripts of <c>database/postgresql/core</c> and then of <c>database/postgresql/nettiller</c>. The store only calls their functions.
/// </para>
/// <para>
/// A device key holds at most 512 Unicode code points, and no string of a version holds U+0000 or half of a surrogate pair. The database keeps a capture time to
/// the microsecond, so that it can read back up to 0.9 microseconds earlier than it was given.
/// </para>
/// <para>
/// A version id is the number of the version in decimal digits. A call that the database does not complete throws <see cref="InvalidOperationException"/> with
/// fixed text and no inner exception, because the message of the database can quote a value of the call.
/// </para>
/// <para>
/// The first call checks that the schema <c>nettiller</c> is at version 2 or later (see <see cref="EnsureSchemaAsync"/>).
/// </para>
/// </remarks>
public sealed class PostgreSqlConfigArchiveStore : IConfigArchiveStore
{
	private const string ADD_STATEMENT = "SELECT status, version_id FROM nettiller.fn_add_config_version($1, $2, $3, $4, $5, $6, $7, $8, $9)";

	private const string COLUMNS = "version_id, device_key, source, name, device_type, config_text, sha256, is_keyed_hash, captured_at, actor";

	private const string LATEST_STATEMENT = "SELECT " + COLUMNS + " FROM nettiller.fn_get_latest_config_version($1, $2)";

	private const string GET_STATEMENT = "SELECT " + COLUMNS + " FROM nettiller.fn_get_config_version($1)";

	private const string LIST_STATEMENT = "SELECT " + COLUMNS + " FROM nettiller.fn_list_config_versions($1, $2, $3)";

	private const string DEVICES_STATEMENT = "SELECT device_key FROM nettiller.fn_list_config_devices()";

	private const string PURGE_STATEMENT = "SELECT nettiller.fn_purge_config_versions($1, $2)";

	private const string SCHEMA = "nettiller";

	private const int REQUIRED_VERSION = 2;

	private const int MAX_KEY_CODE_POINTS = 512;

	private const string CALL_FAILED_MESSAGE = "The PostgreSQL configuration archive could not complete the call.";

	private const string RIGHT_MISSING_MESSAGE = "The database refused the PostgreSQL configuration archive for a missing right. Grant its role USAGE on the schema nettiller and EXECUTE on nettiller.get_version() and the functions of the archive.";

	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private volatile bool _schemaVerified;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlConfigArchiveStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database. The caller owns it.</param>
	/// <param name="options">The archive options.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public PostgreSqlConfigArchiveStore(NpgsqlDataSource dataSource, ConfigArchiveOptions options)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ArgumentNullException.ThrowIfNull(options);

		DataSource = dataSource;
		MaxTextChars = options.MaxTextChars;
	}

	/// <summary>Gets the number of versions that the store keeps for each source of a device; 0, the default, keeps all.</summary>
	/// <value>The running and the startup configuration have a history each, and each keeps this many of its newest versions. An add that stores a version removes the older ones in the same transaction.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public int MaxVersionsPerDevice
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			field = value;
		}
	}

	/// <summary>Gets the data source.</summary>
	internal NpgsqlDataSource DataSource { get; }

	/// <summary>Gets the largest text that the store takes.</summary>
	internal int MaxTextChars { get; }

	/// <summary>Checks that the database holds the <c>nettiller</c> schema at the version the store needs.</summary>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns>A task that completes when the schema is known to be good enough.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the database could not be asked, or the schema is missing or older than version 2, and the message then names the scripts to run.</exception>
	/// <remarks>Every call of the store runs this check first, until it has succeeded once. A host that wants a database that is not ready to fail its start calls it at start.</remarks>
	public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_schemaVerified)
		{
			return;
		}

		try
		{
			NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await VerifySchemaAsync(connection, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (NpgsqlException exception)
		{
			throw Failed(exception, cancellationToken);
		}
	}

	/// <inheritdoc/>
	public async Task<ConfigArchiveAddResult> AddAsync(ConfigArchiveEntry entry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(entry);
		RequireHistory(entry.DeviceKey, entry.Source);
		ArgumentNullException.ThrowIfNull(entry.DeviceType);
		ArgumentNullException.ThrowIfNull(entry.Text);
		ArgumentNullException.ThrowIfNull(entry.Sha256);
		if (entry.Text.Length > MaxTextChars)
		{
			throw new ArgumentException("The text is longer than ConfigArchiveOptions.MaxTextChars.", nameof(entry));
		}

		RequireStorable(entry.Name, nameof(entry));
		RequireStorable(entry.DeviceType, nameof(entry));
		RequireStorable(entry.Text, nameof(entry));
		RequireStorable(entry.Sha256, nameof(entry));
		RequireStorable(entry.Actor, nameof(entry));

		return await CallAsync(
			ADD_STATEMENT,
			[
				Text(entry.DeviceKey),
				Text(entry.Source.ToString()),
				Text(entry.Name),
				Text(entry.DeviceType),
				Text(entry.Text),
				Text(entry.Sha256),
				new NpgsqlParameter<bool> { TypedValue = entry.IsKeyedHash },
				new NpgsqlParameter<DateTimeOffset> { TypedValue = entry.CapturedAt.ToUniversalTime() },
				Text(entry.Actor),
			],
			static async (reader, token) =>
			{
				// The function answers with one row, always.
				_ = await reader.ReadAsync(token).ConfigureAwait(false);
				return new ConfigArchiveAddResult
				{
					Status = string.Equals(reader.GetString(0), "added", StringComparison.Ordinal) ? ConfigArchiveAddStatus.Added : ConfigArchiveAddStatus.Unchanged,
					VersionId = reader.GetInt64(1).ToString(CultureInfo.InvariantCulture),
				};
			},
			cancellationToken,
			MaxVersionsPerDevice == 0 ? null : (connection, transaction, result) => PurgeAsync(connection, transaction, entry.DeviceKey, result, cancellationToken)).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="deviceKey"/> is blank or cannot be stored, or <paramref name="source"/> is not defined.</exception>
	public async Task<ConfigArchiveVersion?> GetLatestAsync(string deviceKey, ConfigSource source, CancellationToken cancellationToken = default)
	{
		RequireHistory(deviceKey, source);

		return await CallAsync(LATEST_STATEMENT, [Text(deviceKey), Text(source.ToString())], ReadOneAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when <paramref name="versionId"/> is not a number in decimal digits.</exception>
	public async Task<ConfigArchiveVersion?> GetAsync(string versionId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(versionId);
		if (!long.TryParse(versionId, NumberStyles.None, CultureInfo.InvariantCulture, out long id))
		{
			throw new ArgumentException("The version id is not a number in decimal digits.", nameof(versionId));
		}

		return await CallAsync(GET_STATEMENT, [new NpgsqlParameter<long> { TypedValue = id }], ReadOneAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<ConfigArchiveVersion>> ListAsync(string deviceKey, ConfigSource source, int max, CancellationToken cancellationToken = default)
	{
		RequireHistory(deviceKey, source);
		ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);

		return await CallAsync(
			LIST_STATEMENT,
			[Text(deviceKey), Text(source.ToString()), new NpgsqlParameter<int> { TypedValue = max }],
			static async (reader, token) =>
			{
				List<ConfigArchiveVersion> versions = [];
				while (await reader.ReadAsync(token).ConfigureAwait(false))
				{
					versions.Add(Version(reader));
				}

				return versions;
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<string>> ListDevicesAsync(CancellationToken cancellationToken = default) =>
		await CallAsync(
			DEVICES_STATEMENT,
			[],
			static async (reader, token) =>
			{
				List<string> keys = [];
				while (await reader.ReadAsync(token).ConfigureAwait(false))
				{
					keys.Add(reader.GetString(0));
				}

				// The database orders by code point, which is not the ordinal order of .NET outside the basic plane.
				keys.Sort(StringComparer.Ordinal);
				return keys;
			},
			cancellationToken).ConfigureAwait(false);

	// Only an add that stored a version can have made a history too long. The add holds the lock of the device until the commit.
	private async Task PurgeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string deviceKey, ConfigArchiveAddResult added, CancellationToken cancellationToken)
	{
		if (added.Status != ConfigArchiveAddStatus.Added)
		{
			return;
		}

		NpgsqlCommand command = new(PURGE_STATEMENT, connection, transaction);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.Add(Text(deviceKey));
			_ = command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = MaxVersionsPerDevice });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task VerifySchemaAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
	{
		if (_schemaVerified)
		{
			return;
		}

		(int version, _) = await PostgreSqlSchema.ReadVersionAsync(connection, SCHEMA, cancellationToken).ConfigureAwait(false);
		if (version < REQUIRED_VERSION)
		{
			throw new InvalidOperationException(PostgreSqlSchema.OutdatedMessage(SCHEMA, version, REQUIRED_VERSION, "configuration archive"));
		}

		_schemaVerified = true;
	}

	private static async Task<ConfigArchiveVersion?> ReadOneAsync(NpgsqlDataReader reader, CancellationToken cancellationToken) =>
		await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Version(reader) : null;

	// The columns in the order of COLUMNS.
	private static ConfigArchiveVersion Version(NpgsqlDataReader reader) => new()
	{
		VersionId = reader.GetInt64(0).ToString(CultureInfo.InvariantCulture),
		Entry = new ConfigArchiveEntry
		{
			DeviceKey = reader.GetString(1),
			Source = Enum.Parse<ConfigSource>(reader.GetString(2)),
			Name = reader.IsDBNull(3) ? null : reader.GetString(3),
			DeviceType = reader.GetString(4),
			Text = reader.GetString(5),
			Sha256 = reader.GetString(6),
			IsKeyedHash = reader.GetBoolean(7),
			CapturedAt = reader.GetFieldValue<DateTimeOffset>(8),
			Actor = reader.IsDBNull(9) ? null : reader.GetString(9),
		},
	};

	private static NpgsqlParameter Text(string? value) => new() { NpgsqlDbType = NpgsqlDbType.Text, Value = (object?)value ?? DBNull.Value };

	private static void RequireHistory(string deviceKey, ConfigSource source)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceKey);
		RequireStorable(deviceKey, nameof(deviceKey));
		if (deviceKey.EnumerateRunes().Count() > MAX_KEY_CODE_POINTS)
		{
			throw new ArgumentException("The device key is longer than 512 characters.", nameof(deviceKey));
		}

		if (!Enum.IsDefined(source))
		{
			throw new ArgumentException("The configuration source is not one that ConfigSource defines.", nameof(source));
		}
	}

	// PostgreSQL text holds no U+0000, and half of a surrogate pair has no UTF-8 form. The failure of the encoder is not chained: it quotes the character.
	private static void RequireStorable(string? value, string parameter)
	{
		if (value is null)
		{
			return;
		}

		if (value.Contains('\0', StringComparison.Ordinal))
		{
			throw new ArgumentException("A member holds U+0000, which the database does not store.", parameter);
		}

		try
		{
			_ = _strictUtf8.GetByteCount(value);
		}
		catch (EncoderFallbackException)
		{
			throw new ArgumentException("A member holds half of a surrogate pair, which has no UTF-8 form.", parameter);
		}
	}

	// A call the caller cancelled stays a cancellation, whatever the database answered with. The database's exception is left out: its text can quote values.
	private static Exception Failed(NpgsqlException exception, CancellationToken cancellationToken) =>
		cancellationToken.IsCancellationRequested
			? new OperationCanceledException("The call to the configuration archive was cancelled.", cancellationToken)
			: new InvalidOperationException(exception is PostgresException { SqlState: PostgresErrorCodes.InsufficientPrivilege } ? RIGHT_MISSING_MESSAGE : CALL_FAILED_MESSAGE);

	// Every function but the list of devices writes, because reading a version records the access. So each call commits, after the whole answer was read.
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are the constants of this class; every value is a parameter.")]
	private async Task<T> CallAsync<T>(string statement, NpgsqlParameter[] parameters, Func<NpgsqlDataReader, CancellationToken, Task<T>> read, CancellationToken cancellationToken,
		Func<NpgsqlConnection, NpgsqlTransaction, T, Task>? then = null)
	{
		cancellationToken.ThrowIfCancellationRequested();
		try
		{
			NpgsqlConnection connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await VerifySchemaAsync(connection, cancellationToken).ConfigureAwait(false);

				// READ COMMITTED whatever the default of the database is: an add refuses any other level.
				NpgsqlTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
				await using (transaction.ConfigureAwait(false))
				{
					T result;
					NpgsqlCommand command = new(statement, connection, transaction);
					await using (command.ConfigureAwait(false))
					{
						command.Parameters.AddRange(parameters);
						NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
						await using (reader.ConfigureAwait(false))
						{
							result = await read(reader, cancellationToken).ConfigureAwait(false);
						}
					}

					if (then is not null)
					{
						await then(connection, transaction, result).ConfigureAwait(false);
					}

					// Not cancelled: a commit given up half way leaves the caller not knowing whether the version was added.
					await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
					return result;
				}
			}
		}
		catch (NpgsqlException exception)
		{
			throw Failed(exception, cancellationToken);
		}
	}

	// An open that is cancelled returns at once; a connection that arrives later goes back to the pool.
	private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
	{
		Task<NpgsqlConnection> opening = DataSource.OpenConnectionAsync(cancellationToken).AsTask();
		try
		{
			return await opening.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			_ = opening.ContinueWith(
				static task =>
				{
					if (task.IsCompletedSuccessfully)
					{
						task.Result.Dispose();
					}
					else
					{
						_ = task.Exception;
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}
	}
}
