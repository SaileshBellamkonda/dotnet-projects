// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Holds the credentials used to authenticate to a network device.
/// </summary>
/// <param name="Username">The account name.</param>
/// <param name="Password">The account password, if password authentication is used; or a secret reference (see <see cref="ISecretDecoder"/>).</param>
/// <param name="PrivilegedModeSecret">The enable (privileged mode) secret, if required; or a secret reference.</param>
/// <param name="PrivateKey">PEM-encoded private key text, if key authentication is used; or a secret reference.</param>
/// <param name="PrivateKeyPassphrase">The passphrase protecting <paramref name="PrivateKey"/>; or a secret reference.</param>
/// <remarks>
/// <para>
/// <see cref="ToString"/> never includes any member so credentials cannot leak through logging or string interpolation.
/// </para>
/// <para>
/// A value of <paramref name="Password"/>, <paramref name="PrivilegedModeSecret"/>, <paramref name="PrivateKey"/> or <paramref name="PrivateKeyPassphrase"/> whose whole text has the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c> is
/// a reference that the secret decoders of the credential domain turn into the secret when a connection is resolved; the record keeps the reference, never the decoded value. Every other value is a literal and is used as it is.
/// </para>
/// </remarks>
public sealed record DeviceCredentials(
	string? Username = null,
	string? Password = null,
	string? PrivilegedModeSecret = null,
	string? PrivateKey = null,
	string? PrivateKeyPassphrase = null)
{
	/// <summary>
	/// Returns a fixed redacted representation.
	/// </summary>
	/// <returns>The string <c>DeviceCredentials { redacted }</c>.</returns>
	public override string ToString() => "DeviceCredentials { redacted }";
}
