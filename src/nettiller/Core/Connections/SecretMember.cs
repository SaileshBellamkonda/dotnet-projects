// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The members of the credentials of a connection that can hold a secret reference, and so are decoded.
/// </summary>
/// <remarks>The names are those of <see cref="DeviceCredentials"/>; they appear in the fixed text of a decoding failure, which names the member and never its value.</remarks>
internal enum SecretMember
{
	/// <summary>The password (<see cref="DeviceCredentials.Password"/>).</summary>
	Password,

	/// <summary>The enable secret (<see cref="DeviceCredentials.PrivilegedModeSecret"/>).</summary>
	PrivilegedModeSecret,

	/// <summary>The private key, which is text of several lines (<see cref="DeviceCredentials.PrivateKey"/>).</summary>
	PrivateKey,

	/// <summary>The passphrase of the private key (<see cref="DeviceCredentials.PrivateKeyPassphrase"/>).</summary>
	PrivateKeyPassphrase,

	/// <summary><see cref="DeviceCredentials.Token"/>.</summary>
	Token,

	/// <summary><see cref="DeviceCredentials.ClientCertificatePem"/>.</summary>
	ClientCertificatePem,

	/// <summary><see cref="DeviceCredentials.ClientCertificateKeyPem"/>.</summary>
	ClientCertificateKeyPem,

	/// <summary>A value of <see cref="DeviceCredentials.Additional"/>.</summary>
	Additional,
}
