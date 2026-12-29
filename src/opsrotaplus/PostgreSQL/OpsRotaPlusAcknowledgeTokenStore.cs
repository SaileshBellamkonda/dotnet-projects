// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Keeps the hashed tokens of acknowledge links in PostgreSQL.</summary>
/// <remarks>Using a token is one conditional statement, so that of concurrent callers only one gets an answer.</remarks>
internal sealed class OpsRotaPlusAcknowledgeTokenStore : IOpsRotaPlusAcknowledgeTokenStore
{
	private readonly NpgsqlDataSource _dataSource;

	private readonly ILogger<OpsRotaPlusAcknowledgeTokenStore>? _logger;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusAcknowledgeTokenStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database that holds the <c>opsrotaplus</c> schema.</param>
	/// <param name="logger">Receives the failures of the store, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public OpsRotaPlusAcknowledgeTokenStore(NpgsqlDataSource dataSource, ILogger<OpsRotaPlusAcknowledgeTokenStore>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		_dataSource = dataSource;
		_logger = logger;
	}

	/// <inheritdoc/>
	public Task CreateAsync(AcknowledgeTokenCreateRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		byte[] hash = ToHash(request.TokenHash, nameof(request));
		if (request.UserId == Guid.Empty)
		{
			throw new ArgumentException("A token needs a user.", nameof(request));
		}

		// timestamptz takes UTC only; a value without a kind is meant as UTC, as in the other stores.
		DateTime expiresAt = request.ExpiresAt.Kind == DateTimeKind.Local
			? request.ExpiresAt.ToUniversalTime()
			: DateTime.SpecifyKind(request.ExpiresAt, DateTimeKind.Utc);

		return ExecuteAsync(
			"""
			INSERT INTO opsrotaplus.ack_tokens (token_hash, alert_id, user_id, expires_at)
			VALUES (@token_hash, @alert_id, @user_id, @expires_at)
			""",
			parameters =>
			{
				parameters.AddWithValue("@token_hash", hash);
				parameters.AddWithValue("@alert_id", request.AlertId);
				parameters.AddWithValue("@user_id", request.UserId);
				parameters.AddWithValue("@expires_at", NpgsqlDbType.TimestampTz, expiresAt);
			},
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false),
			"Failed to keep an acknowledge token",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AcknowledgeToken?> FindAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default)
	{
		byte[] hash = ToHash(tokenHash, nameof(tokenHash));

		return ExecuteAsync<AcknowledgeToken?>(
			"""
			SELECT t.alert_id, t.user_id, t.expires_at <= CURRENT_TIMESTAMP, t.used_at IS NOT NULL, a.status, a.acknowledged_at
			FROM opsrotaplus.ack_tokens AS t
			JOIN opsrotaplus.alerts AS a ON a.id = t.alert_id
			WHERE t.token_hash = @token_hash
			""",
			parameters => parameters.AddWithValue("@token_hash", hash),
			async command =>
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						return null;
					}

					return new AcknowledgeToken
					{
						AlertId = reader.GetGuid(0),
						UserId = reader.GetGuid(1),
						State = reader.GetBoolean(2)
							? AcknowledgeTokenState.Expired
							: reader.GetBoolean(3) ? AcknowledgeTokenState.Used : AcknowledgeTokenState.Unused,
						AlertStatus = OpsRotaPlusAlertStore.ParseStatus(reader.GetString(4)),
						AlertAcknowledgedAt = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(5),
					};
				}
			},
			"Failed to read an acknowledge token",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<AcknowledgeTokenUse?> ConsumeAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default)
	{
		byte[] hash = ToHash(tokenHash, nameof(tokenHash));

		// A second caller waits for the row and then finds used_at set.
		return ExecuteAsync<AcknowledgeTokenUse?>(
			"""
			UPDATE opsrotaplus.ack_tokens AS t
			SET used_at = CURRENT_TIMESTAMP
			FROM opsrotaplus.alerts AS a
			WHERE t.token_hash = @token_hash AND t.used_at IS NULL AND t.expires_at > CURRENT_TIMESTAMP
				AND a.id = t.alert_id AND a.status IN ('open', 'unacknowledged')
			RETURNING t.alert_id, t.user_id
			""",
			parameters => parameters.AddWithValue("@token_hash", hash),
			async command =>
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
						? new AcknowledgeTokenUse { AlertId = reader.GetGuid(0), UserId = reader.GetGuid(1) }
						: null;
				}
			},
			"Failed to use an acknowledge token",
			cancellationToken);
	}

	private static byte[] ToHash(ReadOnlyMemory<byte> tokenHash, string paramName)
		=> tokenHash.Length == IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength
			? tokenHash.ToArray()
			: throw new ArgumentException($"A token hash is {IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength} bytes long.", paramName);

	private async Task<TResult> ExecuteAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		try
		{
			return await OpsRotaPlusCommands.ExecuteAsync(_dataSource, sql, bind, run, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			_logger?.LogException(failureMessage, ex);
			throw;
		}
	}
}
