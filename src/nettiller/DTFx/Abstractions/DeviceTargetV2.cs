// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes one device that an orchestration fans out to.
/// </summary>
/// <param name="Name">A stable, human-readable device name used to correlate results. It is not a metric tag.</param>
/// <param name="Host">The hostname or IP address to connect to.</param>
/// <param name="Port">The TCP port, or <see langword="null"/> to use the worker's configured port.</param>
/// <param name="DeviceType">The device type key, or <see langword="null"/> to use the worker's configured device type.</param>
/// <param name="ServiceKey">
/// The service key of the activity registration that owns this device's credentials, or <see langword="null"/> for the
/// default (unkeyed) registration. Orchestrations schedule activities with <c>CreateClient&lt;T&gt;(target.ServiceKey)</c>;
/// the key selects a credential domain and is never a credential.
/// </param>
/// <param name="Site">An optional site or location label used for grouping and rolling-push planning.</param>
/// <param name="Role">An optional role label (for example <c>core</c> or <c>edge</c>) used for grouping and rolling-push planning.</param>
/// <remarks>
/// <para>
/// <see cref="Tags"/> carries free-form string labels. This type is credential-free by construction; it is used by
/// orchestrations and planners and is not itself an activity request.
/// </para>
/// <para>
/// Two targets are equal when every member is equal and they hold the same tags: keys and values are compared ordinally, in any order. The dictionary stays
/// mutable, because it is the shape that is serialized, and the hash code follows its content: do not change the tags while the target is in a set or is a key.
/// </para>
/// </remarks>
public record DeviceTargetV2(
	string Name,
	string Host,
	int? Port = null,
	string? DeviceType = null,
	string? ServiceKey = null,
	string? Site = null,
	string? Role = null)
{
	/// <summary>
	/// Gets or sets free-form labels attached to the device.
	/// </summary>
	/// <value>A dictionary of labels. Defaults to an empty dictionary.</value>
	public Dictionary<string, string> Tags { get; init; } = [];

	/// <summary>Gets the key that the sessions of this device send for Enter.</summary>
	/// <value><c>CR</c>, <c>LF</c> or <c>CRLF</c> (any case), or one or two carriage return or line feed characters, or <see langword="null"/> (the default) to use the configuration of the worker and the driver. It travels to the worker as <see cref="DeviceConnectionOverrideV2.EnterSequence"/>.</value>
	public string? EnterSequence { get; init; }

	/// <summary>Determines whether another target describes the same device with the same labels.</summary>
	/// <param name="other">The other target, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when every member is equal and both hold the same tags, in any order.</returns>
	public virtual bool Equals(DeviceTargetV2? other) =>
		ReferenceEquals(this, other)
		|| (other is not null
			&& EqualityContract == other.EqualityContract
			&& Name == other.Name
			&& Host == other.Host
			&& Port == other.Port
			&& DeviceType == other.DeviceType
			&& ServiceKey == other.ServiceKey
			&& Site == other.Site
			&& Role == other.Role
			&& EnterSequence == other.EnterSequence
			&& HaveSameTags(Tags, other.Tags));

	/// <summary>Computes a hash code that agrees with <see cref="Equals(DeviceTargetV2)"/>.</summary>
	/// <returns>A hash code that does not depend on the order of the tags.</returns>
	public override int GetHashCode()
	{
		// A sum does not depend on the order in which the entries come.
		int tags = 0;
		foreach (KeyValuePair<string, string> tag in Tags ?? [])
		{
			tags = unchecked(tags + HashCode.Combine(tag.Key, tag.Value));
		}

		return HashCode.Combine(Name, Host, Port, DeviceType, ServiceKey, Site, HashCode.Combine(Role, EnterSequence), tags);
	}

	// A payload can carry a null dictionary although the property is not nullable.
	private static bool HaveSameTags(Dictionary<string, string>? first, Dictionary<string, string>? second)
	{
		if (first is null || second is null)
		{
			return first is null && second is null;
		}

		return first.Count == second.Count && first.OrderBy(static tag => tag.Key, StringComparer.Ordinal).SequenceEqual(second.OrderBy(static tag => tag.Key, StringComparer.Ordinal));
	}
}
