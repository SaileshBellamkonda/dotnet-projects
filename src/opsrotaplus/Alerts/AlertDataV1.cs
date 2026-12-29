// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.OpsRotaPlus.Alerts.Internal;

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>The data of an alert, which level conditions and automation rules read.</summary>
public sealed record AlertDataV1
{
	/// <summary>Gets the source.</summary>
	/// <value>Where the alert came from.</value>
	public required string Source { get; init; }

	/// <summary>Gets the group key.</summary>
	/// <value>The sender's key of the group.</value>
	public required string GroupKey { get; init; }

	/// <summary>Gets the labels.</summary>
	/// <value>The common labels.</value>
	public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the annotations.</summary>
	/// <value>The common annotations.</value>
	public IReadOnlyDictionary<string, string> Annotations { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets the members.</summary>
	/// <value>The member alerts.</value>
	public IReadOnlyList<AlertSignalMemberV1> Members { get; init; } = [];

	/// <summary>Gets the member count.</summary>
	/// <value>The number of member alerts, including those left out.</value>
	public int MemberCount { get; init; }

	/// <summary>Gets whether anything was cut.</summary>
	/// <value><see langword="true"/> when anything was cut.</value>
	public bool Truncated { get; init; }

	/// <summary>Writes the alert data of a signal.</summary>
	/// <param name="signal">The part of a delivery that belongs to one alert.</param>
	/// <returns>The data.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="signal"/> is <see langword="null"/>.</exception>
	public static AlertDataV1 FromSignal(AlertSignalV1 signal)
	{
		ArgumentNullException.ThrowIfNull(signal);

		return new AlertDataV1
		{
			Source = signal.Source,
			GroupKey = signal.GroupKey,
			Labels = signal.Labels,
			Annotations = signal.Annotations,
			Members = signal.Members,
			MemberCount = (int)Math.Min((long)signal.Members.Count + signal.TruncatedCount, int.MaxValue),
			Truncated = signal.TruncatedCount > 0 || signal.Trimmed
		};
	}

	/// <summary>Writes the data as JSON that fits a size.</summary>
	/// <param name="maxBytes">The most bytes of the JSON text in UTF-8.</param>
	/// <returns>
	/// The data. When it is too large it is marked as truncated and loses member annotations, then members, then the
	/// longest annotations, then the longest labels, and last the end of the group key. <c>memberCount</c> stays. A limit
	/// too small for the empty shape, about 200 bytes and the source, is not met.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBytes"/> is below one.</exception>
	public JsonObject ToJson(int maxBytes)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);

		JsonObject data = JsonSerializer.SerializeToNode(this, AlertsJsonContext.Default.AlertDataV1)!.AsObject();
		if (AlertDataTrimmer.Size(data) > maxBytes)
		{
			AlertDataTrimmer.Trim(data, maxBytes);
		}

		return data;
	}
}
