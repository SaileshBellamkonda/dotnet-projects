// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A device configuration as <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/> returns it: text that is safe
/// to display or store, plus a hash for drift detection.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> is redacted with the built-in redaction rules (<see cref="ConfigRedactor"/> describes them), the secret-line and stateful rules that were added to the container and
/// <see cref="NetTillerOptions.SecretLinePatterns"/> when <see cref="NetTillerOptions.RedactConfigSecrets"/> is <see langword="true"/>, which is the default. <see cref="Sha256"/> is always the
/// hash (<see cref="ConfigHash.ComputeNormalized(string?, string?, ConfigNormalizer)"/>) of the <em>normalized, unredacted</em> text, so it is the same
/// whether or not the text was redacted, and a rotated password still changes it. When the caller asked for a keyed hash
/// (<see cref="ConfigRetrievalOptions.KeyedHash"/>) it is the HMAC-SHA256 of that text instead, and <see cref="IsKeyedHash"/> is <see langword="true"/>.
/// </para>
/// <para>
/// The unredacted text is not part of this type. A caller that needs it (a backup that must be restorable) reads it with
/// <see cref="INetTillerClient.ExecuteAsync{T}"/> and <see cref="DeviceSession.GetConfigAsync(ConfigSource, CancellationToken)"/>, which return the
/// text exactly as the device printed it while <see cref="NetTillerOptions.RedactCommandOutput"/> is off (the default), and takes over the duty to protect it.
/// </para>
/// <para>
/// <see cref="ToString"/> never prints <see cref="Text"/>, so a snapshot that is logged by accident leaks no configuration.
/// </para>
/// </remarks>
public sealed record ConfigSnapshot
{
	/// <summary>Gets the configuration text.</summary>
	/// <value>The text as the device printed it, with secret lines masked when <see cref="IsRedacted"/> is <see langword="true"/>.</value>
	public required string Text { get; init; }

	/// <summary>Gets the hash of the configuration.</summary>
	/// <value>
	/// The 64-character upper-case hexadecimal SHA-256 of the normalized, unredacted text, or its HMAC-SHA256 when <see cref="IsKeyedHash"/> is <see langword="true"/>. Compare two of them to detect drift; it does
	/// not depend on <see cref="IsRedacted"/>. A keyed snapshot carries no plain digest: the plain one would let anyone test a guess of a secret in the configuration.
	/// </value>
	public required string Sha256 { get; init; }

	/// <summary>Gets whether <see cref="Sha256"/> is a keyed hash.</summary>
	/// <value><see langword="false"/> by default: a plain SHA-256. Only hashes of the same kind (and, when keyed, made with the same key) can be compared.</value>
	public bool IsKeyedHash { get; init; }

	/// <summary>Gets which configuration was read.</summary>
	/// <value>The <see cref="ConfigSource"/> that was requested.</value>
	public required ConfigSource Source { get; init; }

	/// <summary>Gets whether redaction was applied to <see cref="Text"/>.</summary>
	/// <value>
	/// <see langword="true"/> when <see cref="NetTillerOptions.RedactConfigSecrets"/> was on when the client was made; the text can still be unchanged when it held nothing to mask. It does not say which added rules were in force; the built-in rules always are.
	/// </value>
	public required bool IsRedacted { get; init; }

	/// <summary>Gets the device type the configuration came from.</summary>
	/// <value>The device type key of the session, which selected the normalization patterns of <see cref="Sha256"/>.</value>
	public required string DeviceType { get; init; }

	/// <summary>Returns a description of the snapshot that does not contain its text.</summary>
	/// <returns>The device type, source, redaction flag, text length, and hash.</returns>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"ConfigSnapshot {{ DeviceType = {DeviceType}, Source = {Source}, IsRedacted = {IsRedacted}, Length = {Text.Length}, IsKeyedHash = {IsKeyedHash}, Sha256 = {Sha256} }}");
}
