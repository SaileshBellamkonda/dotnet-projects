// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Keeps calendar feeds in PostgreSQL, by the hash of their token.</summary>
internal sealed class OpsRotaPlusCalendarFeedStore : IOpsRotaPlusCalendarFeedStore
{
	private const string SELECT_FEED = """
		SELECT id, subject_kind, subject_id, created_by, created_at, revoked_at
		FROM opsrotaplus.calendar_feeds
		""";

	private readonly NpgsqlDataSource _dataSource;

	private readonly ILogger<OpsRotaPlusCalendarFeedStore>? _logger;

	/// <summary>Initializes a new instance of the <see cref="OpsRotaPlusCalendarFeedStore"/> class.</summary>
	/// <param name="dataSource">The data source of the database that holds the <c>opsrotaplus</c> schema.</param>
	/// <param name="logger">Receives the failures of the store, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="dataSource"/> is <see langword="null"/>.</exception>
	public OpsRotaPlusCalendarFeedStore(NpgsqlDataSource dataSource, ILogger<OpsRotaPlusCalendarFeedStore>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		_dataSource = dataSource;
		_logger = logger;
	}

	/// <inheritdoc/>
	public Task<Guid> CreateAsync(CalendarFeedCreateRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		byte[] hash = ToHash(request.TokenHash, nameof(request));
		if (request.SubjectId == Guid.Empty)
		{
			throw new ArgumentException("A feed needs a subject.", nameof(request));
		}

		string kind = request.SubjectKind switch
		{
			CalendarFeedSubjectKind.User => "user",
			CalendarFeedSubjectKind.Group => "group",
			_ => throw new ArgumentOutOfRangeException(nameof(request), request.SubjectKind, "Unknown subject kind."),
		};

		return ExecuteAsync(
			"""
			INSERT INTO opsrotaplus.calendar_feeds (token_hash, subject_kind, subject_id)
			VALUES (@token_hash, @subject_kind, @subject_id)
			RETURNING id
			""",
			parameters =>
			{
				parameters.AddWithValue("@token_hash", hash);
				parameters.AddWithValue("@subject_kind", kind);
				parameters.AddWithValue("@subject_id", request.SubjectId);
			},
			async command => await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is Guid id
				? id
				: throw new DataException("The new calendar feed has no identifier."),
			"Failed to create a calendar feed",
			cancellationToken);
	}

	/// <inheritdoc/>
	public async Task<CalendarFeed?> FindByHashAsync(ReadOnlyMemory<byte> tokenHash, CancellationToken cancellationToken = default)
	{
		byte[] hash = ToHash(tokenHash, nameof(tokenHash));
		IReadOnlyList<CalendarFeed> feeds = await QueryAsync(
			$"{SELECT_FEED} WHERE token_hash = @token_hash AND revoked_at IS NULL",
			parameters => parameters.AddWithValue("@token_hash", hash),
			"Failed to find a calendar feed",
			cancellationToken).ConfigureAwait(false);

		return feeds.Count == 0 ? null : feeds[0];
	}

	/// <inheritdoc/>
	public async Task<CalendarFeed?> GetAsync(Guid id, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<CalendarFeed> feeds = await QueryAsync(
			$"{SELECT_FEED} WHERE id = @id",
			parameters => parameters.AddWithValue("@id", id),
			"Failed to read a calendar feed",
			cancellationToken).ConfigureAwait(false);

		return feeds.Count == 0 ? null : feeds[0];
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<CalendarFeed>> ListAsync(string? createdBy = null, CancellationToken cancellationToken = default)
		=> QueryAsync(
			// Two creations in one transaction share created_at, so the identifier only makes the order stable.
			$"""
			{SELECT_FEED}
			WHERE @created_by IS NULL OR created_by = @created_by
			ORDER BY created_at DESC, id
			""",
			parameters => parameters.AddWithValue("@created_by", NpgsqlDbType.Text, (object?)createdBy ?? DBNull.Value),
			"Failed to list calendar feeds",
			cancellationToken);

	/// <inheritdoc/>
	public Task<bool> RevokeAsync(Guid id, CancellationToken cancellationToken = default)
		=> ExecuteAsync(
			"UPDATE opsrotaplus.calendar_feeds SET revoked_at = CURRENT_TIMESTAMP WHERE id = @id AND revoked_at IS NULL",
			parameters => parameters.AddWithValue("@id", id),
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			"Failed to revoke a calendar feed",
			cancellationToken);

	private static byte[] ToHash(ReadOnlyMemory<byte> tokenHash, string paramName)
		=> tokenHash.Length == IOpsRotaPlusCalendarFeedStore.TokenHashLength
			? tokenHash.ToArray()
			: throw new ArgumentException($"A token hash is {IOpsRotaPlusCalendarFeedStore.TokenHashLength} bytes long.", paramName);

	private Task<IReadOnlyList<CalendarFeed>> QueryAsync(string sql, Action<NpgsqlParameterCollection> bind, string failureMessage, CancellationToken cancellationToken)
		=> ExecuteAsync<IReadOnlyList<CalendarFeed>>(
			sql,
			bind,
			async command =>
			{
				List<CalendarFeed> feeds = [];
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						feeds.Add(new CalendarFeed
						{
							Id = reader.GetGuid(0),
							SubjectKind = reader.GetString(1) == "group" ? CalendarFeedSubjectKind.Group : CalendarFeedSubjectKind.User,
							SubjectId = reader.GetGuid(2),
							CreatedBy = reader.GetString(3),
							CreatedAt = reader.GetDateTime(4),
							RevokedAt = await reader.IsDBNullAsync(5, cancellationToken).ConfigureAwait(false) ? null : reader.GetDateTime(5)
						});
					}
				}

				return feeds;
			},
			failureMessage,
			cancellationToken);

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
