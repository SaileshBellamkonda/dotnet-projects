// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// One device of an inventory, as an <see cref="IDeviceInventorySource"/> lists it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Fields.</b> <see cref="Name"/> identifies the entry within a listing and becomes <see cref="DeviceTarget.Name"/>; <see cref="Host"/> is the address, <see cref="Port"/>, <see cref="DeviceType"/>, <see cref="DeviceKey"/>
/// and <see cref="EnterSequence"/> are the optional parts of a <see cref="DeviceTarget"/>, and <see cref="CredentialDomain"/> is the service key of the credential domain (the keyed <see cref="INetTillerClient"/>) the device belongs to. A device target has no place for
/// the domain, so <see cref="ToTarget"/> does not carry it: the host reads it from the entry and picks the client. <see cref="Attributes"/> are free text pairs (a site, a role, a rack) that NetTiller never interprets.
/// </para>
/// <para>
/// <b>No secrets.</b> An entry holds no password, key or token; the credential domain is a name and the credentials come from the provider of that domain. A source must not put a secret into <see cref="Attributes"/> either.
/// </para>
/// <para>
/// <b>Valid text.</b> The identifying fields (<see cref="Name"/>, <see cref="Host"/>, <see cref="DeviceType"/>, <see cref="CredentialDomain"/>, <see cref="DeviceKey"/>) are not blank, have no white space at either end and hold no
/// control character and no Unicode line or paragraph separator (U+2028, U+2029), so a line break cannot forge a log line; a port is from 1 to 65535; a device key has at most 512 characters. The record does not check this when it is created, so a hand-built entry can be wrong; the sources of
/// this library list valid entries only, and <see cref="ToTarget"/> refuses an entry that is not. Attribute values are not restricted.
/// </para>
/// <para>
/// <b>Equality.</b> Two entries are equal when their fields are equal and their attributes hold the same pairs; the attribute map is copied when it is assigned, so the dictionary a creator keeps cannot change the entry.
/// </para>
/// </remarks>
public sealed record DeviceInventoryEntry
{
	/// <summary>The fixed text of an entry that cannot become a device target.</summary>
	internal const string NOT_CONVERTIBLE_MESSAGE = "The inventory entry cannot be turned into a device target. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.";

	private const int MAX_PORT = 65535;

	private FrozenDictionary<string, string> _attributes = FrozenDictionary<string, string>.Empty;

	/// <summary>Gets the name of the entry.</summary>
	/// <value>The name of the device in the inventory; it is unique within one listing, ignoring case.</value>
	public required string Name { get; init; }

	/// <summary>Gets the host name or address of the device.</summary>
	/// <value>The host, used as written.</value>
	public required string Host { get; init; }

	/// <summary>Gets the TCP port of the device.</summary>
	/// <value>A port from 1 to 65535, or <see langword="null"/> to use the port of the credential domain.</value>
	public int? Port { get; init; }

	/// <summary>Gets the device type key of the device.</summary>
	/// <value>For example <c>cisco_ios</c>, or <see langword="null"/> to use the device type of the credential domain.</value>
	public string? DeviceType { get; init; }

	/// <summary>Gets the credential domain the device belongs to.</summary>
	/// <value>The service key of the domain, or <see langword="null"/> for the default domain. A name only: never a credential.</value>
	public string? CredentialDomain { get; init; }

	/// <summary>Gets the identity of the device that is stable across addresses.</summary>
	/// <value>An inventory or CMDB key of at most 512 characters, or <see langword="null"/>; see <see cref="DeviceTarget.DeviceKey"/>.</value>
	public string? DeviceKey { get; init; }

	/// <summary>Gets the key that the sessions of the device send for Enter.</summary>
	/// <value>One or two carriage returns or line feeds, or one of the names <c>CR</c>, <c>LF</c> and <c>CRLF</c> (<see cref="EnterSequenceText"/>), exactly as the source gave it, or <see langword="null"/>; see <see cref="DeviceTarget.EnterSequence"/>.</value>
	public string? EnterSequence { get; init; }

	/// <summary>Gets the free text attributes of the device.</summary>
	/// <value>A read-only map that compares keys exactly; empty by default. Assigning a map copies it.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> map is assigned.</exception>
	public IReadOnlyDictionary<string, string> Attributes
	{
		get => _attributes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_attributes = value.ToFrozenDictionary(StringComparer.Ordinal);
		}
	}

	/// <summary>Gets whether the entry can become a device target: its text is valid, and its port and device key are in range.</summary>
	/// <value><see langword="true"/> when <see cref="ToTarget"/> would succeed.</value>
	internal bool IsConvertible =>
		IsText(Name)
		&& IsText(Host)
		&& (Port is null or (>= 1 and <= MAX_PORT))
		&& IsOptionalText(DeviceType)
		&& IsOptionalText(CredentialDomain)
		&& (DeviceKey is null || (IsText(DeviceKey) && DeviceKey.Length <= DeviceIdentity.MAX_KEY_LENGTH))
		&& (EnterSequence is null || EnterSequenceText.TryParse(EnterSequence, out _, out _));

	/// <summary>Converts the entry to the device target that every client call takes.</summary>
	/// <returns>A target with the host, port, device type, name and device key of the entry and no credentials; the credential domain is not part of a target.</returns>
	/// <exception cref="InvalidOperationException">The entry is not valid (see the remarks of the type); the message is fixed text and quotes no field.</exception>
	public DeviceTarget ToTarget()
	{
		if (!IsConvertible)
		{
			throw new InvalidOperationException(NOT_CONVERTIBLE_MESSAGE);
		}

		return new DeviceTarget(Host, Port, DeviceType, Name, DeviceKey: DeviceKey) { EnterSequence = EnterSequence };
	}

	/// <summary>Determines whether another entry has the same fields and the same attributes.</summary>
	/// <param name="other">The other entry.</param>
	/// <returns><see langword="true"/> when the entries are equal.</returns>
	public bool Equals(DeviceInventoryEntry? other) =>
		other is not null
		&& Name == other.Name
		&& Host == other.Host
		&& Port == other.Port
		&& DeviceType == other.DeviceType
		&& CredentialDomain == other.CredentialDomain
		&& DeviceKey == other.DeviceKey
		&& EnterSequence == other.EnterSequence
		&& SameAttributes(other._attributes);

	/// <summary>Gets a hash code that agrees with <see cref="Equals(DeviceInventoryEntry?)"/>.</summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() => HashCode.Combine(Name, Host, Port, DeviceType, CredentialDomain, DeviceKey, EnterSequence, _attributes.Count);

	private static bool IsText([NotNullWhen(true)] string? value) =>
		!string.IsNullOrWhiteSpace(value)
		&& value.AsSpan().Trim().Length == value.Length
		&& !value.Any(static character => char.IsControl(character) || character is '\u2028' or '\u2029');

	private static bool IsOptionalText(string? value) => value is null || IsText(value);

	private bool SameAttributes(FrozenDictionary<string, string> other) =>
		_attributes.Count == other.Count
		&& _attributes.All(pair => other.TryGetValue(pair.Key, out string? value) && value == pair.Value);
}
