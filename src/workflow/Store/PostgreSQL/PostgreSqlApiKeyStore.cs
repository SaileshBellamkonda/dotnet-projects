// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// PostgreSQL implementation of <see cref="IWorkflowApiKeyStore"/>.
/// </summary>
/// <remarks>
/// Registered once per deployment, not per hub — unlike <see cref="PostgreSqlWorkflowStore"/>, which is bound to
/// exactly one hub via <see cref="PostgreSqlWorkflowStoreOptions.HubName"/>, this store takes the hub name as a
/// call parameter on every member, matching <see cref="IWorkflowApiKeyStore"/>'s own shape.
/// <para>
/// <strong>The raw key never reaches the database.</strong> The store computes an HMAC-SHA3-256 of the hub name and the key
/// under a pepper of the application (<see cref="PostgreSqlApiKeyStoreOptions"/>), and the database keeps that value and
/// the pepper's version and compares by equality. Who can write to the database but holds no pepper can therefore not
/// register a key that works, nor move one to another hub.
/// </para>
/// <para>
/// The secret of an issued key is 256 random bits, so a slow password hash would add nothing.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "Instantiated via dependency injection and registered as IWorkflowApiKeyStore.")]
internal sealed class PostgreSqlApiKeyStore : IWorkflowApiKeyStore
{
	/// <summary>The SQLSTATE <c>WORKFLOW.SP_REVOKE_API_KEY</c> raises when no active key matches the given ID.</summary>
	private const string API_KEY_NOT_FOUND_SQL_STATE = "DT004";

	/// <summary>The unique constraint a taken public id violates.</summary>
	private const string KEY_PREFIX_CONSTRAINT = "uq_api_keys_key_prefix";

	/// <summary>The length of the public id inside a raw key.</summary>
	private const int PUBLIC_ID_LENGTH = 12;

	/// <summary>The characters of a public id.</summary>
	private const string PUBLIC_ID_ALPHABET = "abcdefghijklmnopqrstuvwxyz0123456789";

	private readonly NpgsqlDataSource _dataSource;

	/// <summary>The decoded peppers by version. The first is the one new keys are stored under.</summary>
	private readonly (short Version, byte[] Pepper)[] _peppers;

	/// <summary>Initializes a new instance of the <see cref="PostgreSqlApiKeyStore"/> class.</summary>
	/// <param name="dataSource">The <see cref="NpgsqlDataSource"/> for database connections.</param>
	/// <param name="options">The peppers keys are stored and verified under, read once.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="options"/> breaks a rule; the message names the option and quotes no value.</exception>
	/// <exception cref="PlatformNotSupportedException">Thrown when the platform provides no HMAC-SHA3-256.</exception>
	internal PostgreSqlApiKeyStore(NpgsqlDataSource dataSource, PostgreSqlApiKeyStoreOptions options)
	{
		ArgumentNullException.ThrowIfNull(dataSource);
		ArgumentNullException.ThrowIfNull(options);

		if (!HMACSHA3_256.IsSupported)
		{
			throw new PlatformNotSupportedException(PostgreSqlApiKeyStoreOptionsValidator.UNSUPPORTED_PLATFORM_MESSAGE);
		}

		ValidateOptionsResult validation = new PostgreSqlApiKeyStoreOptionsValidator().Validate(name: null, options);
		if (validation.Failed)
		{
			throw new ArgumentException(validation.FailureMessage, nameof(options));
		}

		_dataSource = dataSource;
		_peppers =
		[
			(options.PepperVersion, Decode(options.Pepper)),
			.. options.AcceptedPeppers.Select(static accepted => (accepted.Version, Decode(accepted.Value))),
		];

		static byte[] Decode(string? value)
		{
			_ = PostgreSqlApiKeyStoreOptionsValidator.TryDecodePepper(value, out byte[] pepper);
			return pepper;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when an argument is empty, or <paramref name="hubName"/> is one no hub can have: not valid UTF-16, or longer than 255 characters.</exception>
	/// <exception cref="WorkflowStoreException">The database call failed.</exception>
	public async Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(scopes);

		try
		{
			try
			{
				return await InsertKeyAsync(hubName, name, scopes, cancellationToken).ConfigureAwait(false);
			}
			catch (PostgresException ex) when (string.Equals(ex.SqlState, PostgresErrorCodes.UniqueViolation, StringComparison.Ordinal)
				&& string.Equals(ex.ConstraintName, KEY_PREFIX_CONSTRAINT, StringComparison.Ordinal))
			{
				// The public id is taken, about one chance in 2^62 for each pair of keys: one more key, not a loop.
				return await InsertKeyAsync(hubName, name, scopes, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw PostgreSqlExceptions.Translate(ex);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ApiKeyNotFoundException">Thrown when <paramref name="hubName"/> has no active key with <paramref name="keyId"/>.</exception>
	/// <exception cref="WorkflowStoreException">The database call failed.</exception>
	public async Task RevokeKeyAsync(string hubName, Guid keyId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);

		try
		{
			await _dataSource.ExecuteNonQueryAsync(
				"CALL WORKFLOW.SP_REVOKE_API_KEY(@P_HUB_NAME, @P_ID)",
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB_NAME", hubName);
					parameters.AddWithValue("P_ID", keyId);
				},
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (PostgresException ex) when (string.Equals(ex.SqlState, API_KEY_NOT_FOUND_SQL_STATE, StringComparison.Ordinal))
		{
			throw new ApiKeyNotFoundException(ex.MessageText, ex);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw PostgreSqlExceptions.Translate(ex);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreException">The database call failed.</exception>
	public async Task<IReadOnlyList<ApiKeyMetadata>> ListKeysAsync(string hubName, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);

		try
		{
			List<ApiKeyMetadata> keys = [];
			await foreach (ApiKeyMetadata key in _dataSource.ExecuteReaderStreamAsync(
				"SELECT * FROM WORKFLOW.FN_LIST_API_KEYS(@P_HUB_NAME)",
				ReadMetadataAsync,
				parameterConfigurator: parameters => parameters.AddWithValue("P_HUB_NAME", hubName),
				cancellationToken: cancellationToken).ConfigureAwait(false))
			{
				keys.Add(key);
			}

			return keys;
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw PostgreSqlExceptions.Translate(ex);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="WorkflowStoreException">The database call failed.</exception>
	public async Task<string?> ValidateKeyAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(hubName);
		ArgumentException.ThrowIfNullOrWhiteSpace(presentedKey);

		if (!ApiKeyFormat.IsWellFormed(presentedKey))
		{
			// Not the shape of any key this store issues, so it can never match.
			return null;
		}

		// One MAC for each known pepper: normally one, two while a rotation is under way.
		short[] versions = new short[_peppers.Length];
		byte[][] macs = new byte[_peppers.Length][];
		for (int i = 0; i < _peppers.Length; i++)
		{
			versions[i] = _peppers[i].Version;
			macs[i] = new byte[ApiKeyMac.MAC_LENGTH];
			if (!ApiKeyMac.TryCompute(_peppers[i].Pepper, hubName, presentedKey, macs[i]))
			{
				// A hub name no stored key can have.
				return null;
			}
		}

		try
		{
			return await _dataSource.ExecuteReaderFirstAsync(
				"SELECT * FROM WORKFLOW.FN_VALIDATE_API_KEY(@P_HUB_NAME, @P_KEY_PREFIX, @P_PEPPER_VERSIONS, @P_KEY_DIGESTS)",
				record => Task.FromResult(record.GetFieldValue<string>(record.GetOrdinal("scopes"))),
				parameterConfigurator: parameters =>
				{
					parameters.AddWithValue("P_HUB_NAME", hubName);
					parameters.AddWithValue("P_KEY_PREFIX", presentedKey[..ApiKeyFormat.PREFIX_LENGTH]);
					parameters.AddWithValue("P_PEPPER_VERSIONS", NpgsqlDbType.Array | NpgsqlDbType.Smallint, versions);
					parameters.AddWithValue("P_KEY_DIGESTS", NpgsqlDbType.Array | NpgsqlDbType.Bytea, macs);
				},
				cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is PostgresException or NpgsqlException)
		{
			throw PostgreSqlExceptions.Translate(ex);
		}
	}

	private async Task<ApiKeyCreated> InsertKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken)
	{
		string publicId = RandomNumberGenerator.GetString(PUBLIC_ID_ALPHABET, PUBLIC_ID_LENGTH);
		string rawKey = $"wfk_{publicId}_{Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))}";

		(short version, byte[] pepper) = _peppers[0];
		byte[] mac = new byte[ApiKeyMac.MAC_LENGTH];
		if (!ApiKeyMac.TryCompute(pepper, hubName, rawKey, mac))
		{
			throw new ArgumentException("The hub name is not one a hub can have: it is not valid UTF-16 or is longer than 255 characters.", nameof(hubName));
		}

		(Guid Id, string KeyPrefix, DateTime CreatedAt) created = await _dataSource.ExecuteReaderFirstAsync(
			"CALL WORKFLOW.SP_CREATE_API_KEY(@P_HUB_NAME, @P_NAME, @P_SCOPES, @P_PUBLIC_ID, @P_KEY_DIGEST, @P_PEPPER_VERSION, NULL, NULL, NULL)",
			record => Task.FromResult((
				record.GetFieldValue<Guid>(0),
				record.GetFieldValue<string>(1),
				record.GetFieldValue<DateTime>(2))),
			parameterConfigurator: parameters =>
			{
				parameters.AddWithValue("P_HUB_NAME", hubName);
				parameters.AddWithValue("P_NAME", name);
				parameters.AddWithValue("P_SCOPES", scopes);
				parameters.AddWithValue("P_PUBLIC_ID", publicId);
				parameters.AddWithValue("P_KEY_DIGEST", NpgsqlDbType.Bytea, mac);
				parameters.AddWithValue("P_PEPPER_VERSION", NpgsqlDbType.Smallint, version);
			},
			cancellationToken: cancellationToken).ConfigureAwait(false);

		return new ApiKeyCreated
		{
			Id = created.Id,
			HubName = hubName,
			Name = name,
			RawKey = rawKey,
			KeyPrefix = created.KeyPrefix,
			Scopes = scopes,
			CreatedAt = created.CreatedAt,
		};
	}

	private static Task<ApiKeyMetadata> ReadMetadataAsync(IPostgreSqlRecord record) =>
		Task.FromResult(new ApiKeyMetadata
		{
			Id = record.GetFieldValue<Guid>(record.GetOrdinal("id")),
			HubName = record.GetFieldValue<string>(record.GetOrdinal("hub_name")),
			Name = record.GetFieldValue<string>(record.GetOrdinal("name")),
			KeyPrefix = record.GetFieldValue<string>(record.GetOrdinal("key_prefix")),
			Scopes = record.GetFieldValue<string>(record.GetOrdinal("scopes")),
			IsActive = record.GetFieldValue<bool>(record.GetOrdinal("is_active")),
			CreatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("created_at")),
			UpdatedAt = record.GetFieldValue<DateTime>(record.GetOrdinal("updated_at")),
		});
}
