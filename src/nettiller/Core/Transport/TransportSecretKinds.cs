// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// The kinds of secret that a transport can authenticate with.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="TransportDescriptor"/> lists the kinds its transport accepts in <see cref="TransportDescriptor.AcceptedSecrets"/>, so that the core can tell what a credential domain must supply for the protocol it uses without naming the protocol.
/// The kinds are flags: a transport that accepts a password or a private key lists both.
/// </para>
/// </remarks>
[Flags]
public enum TransportSecretKinds
{
	/// <summary>No kind: the core makes no statement about the secrets of the transport, which checks what its protocol needs itself.</summary>
	None = 0,

	/// <summary>A password (<see cref="DeviceCredentials.Password"/>).</summary>
	Password = 1,

	/// <summary>Private key material or the path of a private key file (<see cref="DeviceCredentials.PrivateKey"/> and <see cref="NetTillerOptions.PrivateKeyPath"/>).</summary>
	PrivateKey = 2,

	/// <summary>A token. A descriptor may store the number, and it does not change.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	Token = 4,

	/// <summary>A client certificate with its key. A descriptor may store the number, and it does not change.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	ClientCertificate = 8,
}
