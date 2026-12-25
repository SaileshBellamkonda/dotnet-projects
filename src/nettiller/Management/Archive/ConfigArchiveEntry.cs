// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// One captured device configuration as it is given to an <see cref="IConfigArchiveStore"/>.
/// </summary>
/// <remarks>
/// <para>
/// Two entries are equal when every member is equal. A store decides whether a version is new by <see cref="Sha256"/> and <see cref="Text"/> alone
/// (see <see cref="IConfigArchiveStore"/>).
/// </para>
/// <para>
/// <see cref="ToString"/> never prints <see cref="Text"/>, so an entry that is logged by accident leaks no configuration.
/// </para>
/// </remarks>
public sealed record ConfigArchiveEntry
{
	/// <summary>Gets the key that the versions of one device are kept under.</summary>
	/// <value>The archive key of the device.</value>
	public required string DeviceKey { get; init; }

	/// <summary>Gets the name of the device.</summary>
	/// <value>The name, or <see langword="null"/> when the device has none.</value>
	public string? Name { get; init; }

	/// <summary>Gets which configuration was read.</summary>
	/// <value>The <see cref="ConfigSource"/> of the capture.</value>
	public required ConfigSource Source { get; init; }

	/// <summary>Gets the device type the configuration came from.</summary>
	/// <value>The device type key of the session.</value>
	public required string DeviceType { get; init; }

	/// <summary>Gets the configuration text.</summary>
	/// <value>The redacted and normalized text, at most <see cref="ConfigArchiveOptions.MaxTextChars"/> characters.</value>
	public required string Text { get; init; }

	/// <summary>Gets the hash of the configuration.</summary>
	/// <value>The hash of the normalized, unredacted text, as <see cref="ConfigSnapshot.Sha256"/> gives it.</value>
	public required string Sha256 { get; init; }

	/// <summary>Gets whether <see cref="Sha256"/> is a keyed hash.</summary>
	/// <value><see langword="true"/> for an HMAC-SHA256; only hashes of the same kind can be compared.</value>
	public bool IsKeyedHash { get; init; }

	/// <summary>Gets when the configuration was captured.</summary>
	/// <value>The time of the capture.</value>
	public required DateTimeOffset CapturedAt { get; init; }

	/// <summary>Gets who the capture was made for.</summary>
	/// <value>The identity of the actor of the target, or <see langword="null"/> when the target names none.</value>
	public string? Actor { get; init; }

	/// <summary>Returns a description of the entry that does not contain its text.</summary>
	/// <returns>The device key, source, device type, text length and capture time.</returns>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"ConfigArchiveEntry {{ DeviceKey = {DeviceKey}, Source = {Source}, DeviceType = {DeviceType}, Length = {Text.Length}, CapturedAt = {CapturedAt:O} }}");
}
