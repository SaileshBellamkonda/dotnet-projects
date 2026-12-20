// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What a platform states about one of the protocols that its devices speak besides a command line, held in an <see cref="EndpointHintsExtension"/>.
/// </summary>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record EndpointHint
{
	/// <summary>Gets the key of the protocol, as its package registers it.</summary>
	/// <value>1 to 32 lower-case ASCII letters, digits or hyphens that starts with a letter; for example the key that the package of a protocol publishes as a constant.</value>
	public required string Protocol { get; init; }

	/// <summary>Gets the port the devices of the platform serve the protocol on.</summary>
	/// <value>1 to 65535, or <see langword="null"/> (the default) for the port of the protocol.</value>
	public int? Port { get; init; }

	/// <summary>Gets the settings that the package of the protocol reads.</summary>
	/// <value>Names and values, empty by default; the package of the protocol says which it knows and ignores the rest. The dictionary is copied when it is assigned.</value>
	public IReadOnlyDictionary<string, string> Settings { get; init => field = value is null ? FrozenDictionary<string, string>.Empty : value.ToFrozenDictionary(StringComparer.Ordinal); } =
		FrozenDictionary<string, string>.Empty;

	/// <summary>Determines whether another hint states the same, its settings compared by content.</summary>
	/// <param name="other">The other hint.</param>
	/// <returns><see langword="true"/> when the protocol, the port and every setting are the same.</returns>
	public bool Equals(EndpointHint? other) =>
		ReferenceEquals(this, other)
		|| (other is not null
			&& Protocol == other.Protocol
			&& Port == other.Port
			&& Settings.Count == other.Settings.Count
			&& Settings.All(setting => other.Settings.TryGetValue(setting.Key, out string? value) && value == setting.Value));

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(Protocol, Port, Settings.Count);
}
