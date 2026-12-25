// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using GoldBull.Connections.PostgreSQL.Internal;
using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Keeps the tokens of OAuth2 clients in PostgreSQL, encrypted, so that worker processes share them.</summary>
/// <param name="dataSource">The database.</param>
/// <param name="dataSourceServiceKey">The key of the data source, for messages.</param>
/// <param name="options">The namespace and the references of the keys.</param>
/// <param name="secrets">Reads the keys.</param>
/// <param name="requestTimeout">How long an update, which asks the token endpoint, may take; 30 seconds when not set.</param>
/// <remarks>
/// An update holds a transaction with an advisory lock on the key, so one worker at a time asks the token endpoint. The connection is
/// held that long, which is why the request is limited.
/// </remarks>
internal sealed class PostgreSqlOAuth2TokenStore(
	NpgsqlDataSource dataSource,
	string? dataSourceServiceKey,
	PostgreSqlOAuth2TokenStoreOptions options,
	IConnectionSecrets secrets,
	TimeSpan? requestTimeout = null) : IOAuth2TokenStore
{
	private const string SCHEMA = "connections";
	private const int REQUIRED_VERSION = 1;
	private const int MAX_NAMESPACE_LENGTH = 128;
	private const int COMMAND_TIMEOUT_SECONDS = 10;

	private readonly TimeSpan _requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(30);

	/// <inheritdoc />
	public async ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		using TokenKeys keys = await ReadKeysAsync(cancellationToken).ConfigureAwait(false);
		NpgsqlCommand command = dataSource.CreateCommand("SELECT CONNECTIONS.FN_GET_TOKEN(@P_NAMESPACE, @P_TOKEN_KEY)");
		await using (command.ConfigureAwait(false))
		{
			AddKey(command, key);
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is byte[] payload
				? keys.Decrypt(payload, Row(key))
				: null;
		}
	}

	/// <inheritdoc />
	public async ValueTask<OAuth2TokenState> UpdateAsync(
		string key,
		Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(update);

		// Read before the update: once the server has replaced a refresh token, nothing may stand between it and the save
		using TokenKeys keys = await ReadKeysAsync(cancellationToken).ConfigureAwait(false);
		byte[] row = Row(key);

		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				await LockAsync(transaction, row, cancellationToken).ConfigureAwait(false);

				byte[]? kept;
				NpgsqlCommand read = Command(transaction, "SELECT CONNECTIONS.FN_CLAIM_TOKEN(@P_NAMESPACE, @P_TOKEN_KEY)", key);
				await using (read.ConfigureAwait(false))
				{
					kept = await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as byte[];
				}

				OAuth2TokenState? current = kept is null ? null : keys.Decrypt(kept, row);
				OAuth2TokenState next = await RequestAsync(update, current, cancellationToken).ConfigureAwait(false);

				// From here the caller's token is not observed: a refresh token that the server replaced is lost unless it is kept
				if (!ReferenceEquals(next, current))
				{
					NpgsqlCommand save = Command(transaction, "CALL CONNECTIONS.SP_SAVE_TOKEN(@P_NAMESPACE, @P_TOKEN_KEY, @P_PAYLOAD)", key);
					await using (save.ConfigureAwait(false))
					{
						_ = save.Parameters.AddWithValue("P_PAYLOAD", NpgsqlDbType.Bytea, keys.Encrypt(next, row));
						_ = await save.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
					}
				}

				NpgsqlCommand record = Command(transaction, "CALL CONNECTIONS.SP_RECORD_TOKEN_ACCESS(@P_NAMESPACE, @P_TOKEN_KEY)", key);
				await using (record.ConfigureAwait(false))
				{
					_ = await record.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
				}

				await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
				return next;
			}
		}
	}

	/// <summary>Fails unless the settings, the database and every kept token of the namespace can be used.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe.</param>
	/// <returns>A task that completes when the store can be used.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the store cannot be used.</exception>
	public async Task CheckAsync(CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(options.Namespace) || options.Namespace.Length > MAX_NAMESPACE_LENGTH)
		{
			throw new InvalidOperationException($"The token store needs a {nameof(options.Namespace)} of 1 to {MAX_NAMESPACE_LENGTH} characters.");
		}

		using TokenKeys keys = await ReadKeysAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			(int version, PostgresException? missing) = await PostgreSqlSchema.ReadVersionAsync(dataSource, SCHEMA, cancellationToken).ConfigureAwait(false);
			if (version < REQUIRED_VERSION)
			{
				throw new InvalidOperationException(
					PostgreSqlSchema.OutdatedMessage(SCHEMA, version, REQUIRED_VERSION, "token store", dataSourceServiceKey), missing);
			}

			NpgsqlCommand list = dataSource.CreateCommand("SELECT token_key, payload FROM CONNECTIONS.FN_LIST_TOKENS(@P_NAMESPACE)");
			await using (list.ConfigureAwait(false))
			{
				_ = list.Parameters.AddWithValue("P_NAMESPACE", NpgsqlDbType.Text, options.Namespace);
				NpgsqlDataReader reader = await list.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						string key = await reader.GetFieldValueAsync<string>(0, cancellationToken).ConfigureAwait(false);
						_ = keys.Decrypt(await reader.GetFieldValueAsync<byte[]>(1, cancellationToken).ConfigureAwait(false), Row(key));
					}
				}
			}
		}
		catch (NpgsqlException exception) when (!cancellationToken.IsCancellationRequested)
		{
			throw new InvalidOperationException("The database of the token store cannot be used.", exception);
		}
	}

	private ValueTask<TokenKeys> ReadKeysAsync(CancellationToken cancellationToken) =>
		TokenKeys.ReadAsync(secrets, options.EncryptionKey, options.PreviousEncryptionKey, cancellationToken);

	// Names a row for the lock and as associated data. Each part is preceded by its length, so no two rows read alike.
	private byte[] Row(string key) =>
		Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"oauth2-token:{options.Namespace.Length}:{options.Namespace}{key.Length}:{key}"));

	private async Task LockAsync(NpgsqlTransaction transaction, byte[] row, CancellationToken cancellationToken)
	{
		// A shorter limit of the server would end the transaction during the token request
		NpgsqlCommand idle = new("SELECT set_config('idle_in_transaction_session_timeout', @P_TIMEOUT, TRUE)", transaction.Connection, transaction);
		await using (idle.ConfigureAwait(false))
		{
			_ = idle.Parameters.AddWithValue("P_TIMEOUT", (_requestTimeout * 2).TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture));
			_ = await idle.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		// The other holder may take a whole request and its save
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_requestTimeout * 2);
		try
		{
			await transaction.AcquireAdvisoryLockAsync(BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(row)), limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException("Another update of the token did not finish within its time limit.");
		}
	}

	private async Task<OAuth2TokenState> RequestAsync(
		Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
		OAuth2TokenState? current,
		CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_requestTimeout);
		try
		{
			return await update(current, limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException("The update of the token did not finish within its time limit.");
		}
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of this class.")]
	private NpgsqlCommand Command(NpgsqlTransaction transaction, string statement, string key)
	{
		NpgsqlCommand command = new(statement, transaction.Connection, transaction) { CommandTimeout = COMMAND_TIMEOUT_SECONDS };
		AddKey(command, key);
		return command;
	}

	private void AddKey(NpgsqlCommand command, string key)
	{
		_ = command.Parameters.AddWithValue("P_NAMESPACE", NpgsqlDbType.Text, options.Namespace);
		_ = command.Parameters.AddWithValue("P_TOKEN_KEY", NpgsqlDbType.Text, key);
	}
}
