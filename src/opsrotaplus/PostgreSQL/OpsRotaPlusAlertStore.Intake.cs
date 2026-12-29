// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <content>The members of <see cref="IOpsRotaPlusAlertIntakeStore"/>.</content>
internal sealed partial class OpsRotaPlusAlertStore : IOpsRotaPlusAlertIntakeStore
{
	/// <inheritdoc/>
	public Task<Alert?> FindOpenAsync(string dedupKey, CancellationToken cancellationToken = default)
	{
		ThrowIfEmptyOrTooLong(dedupKey, MAX_DEDUP_KEY_LENGTH, nameof(dedupKey));

		return QueryAlertAsync(
			$"{SELECT_ALERT} WHERE dedup_key = @dedup_key AND status <> 'resolved'",
			parameters => parameters.AddWithValue("@dedup_key", dedupKey),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<Alert?> FindLastResolvedAsync(string dedupKey, CancellationToken cancellationToken = default)
	{
		ThrowIfEmptyOrTooLong(dedupKey, MAX_DEDUP_KEY_LENGTH, nameof(dedupKey));

		return QueryAlertAsync(
			$"{SELECT_ALERT} WHERE dedup_key = @dedup_key AND status = 'resolved' ORDER BY resolved_at DESC, id DESC LIMIT 1",
			parameters => parameters.AddWithValue("@dedup_key", dedupKey),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> UpdateDataAsync(Guid alertId, JsonNode expectedData, JsonNode data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(expectedData);
		ArgumentNullException.ThrowIfNull(data);

		// data = @data lets a repeated call answer true.
		return ChangeAsync(
			"UPDATE opsrotaplus.alerts SET data = @data WHERE id = @id AND status <> 'resolved' AND (data = @expected OR data = @data)",
			parameters =>
			{
				parameters.AddWithValue("@id", alertId);
				parameters.AddWithValue("@expected", NpgsqlDbType.Jsonb, expectedData);
				parameters.AddWithValue("@data", NpgsqlDbType.Jsonb, data);
			},
			"Failed to update the data of an alert",
			cancellationToken);
	}
}
