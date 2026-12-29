// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What the client side of a transport is set up with.</summary>
/// <remarks>Specification: RFC 4253 sections 4 to 11; RFC 4251 section 4.1 for the host key.</remarks>
public sealed class SshClientTransportOptions : SshTransportOptions
{
	/// <summary>Gets or sets the host name the server was asked for, which host key verification uses.</summary>
	/// <value>Required.</value>
	public required string HostName { get; set; }

	/// <summary>Gets or sets the port.</summary>
	/// <value>22 by default.</value>
	public int Port { get; set; } = 22;

	/// <summary>Gets or sets what decides whether a host key is trusted.</summary>
	/// <value>Required.</value>
	public required ISshHostKeyVerifier HostKeyVerifier { get; set; }

	/// <summary>Gets or sets a value indicating whether the first key exchange packet is sent with the first KEXINIT.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool SendGuessedKeyExchange { get; set; }

	/// <summary>Gets or sets what is told about lines the server sends before its identification.</summary>
	/// <value><see langword="null"/> drops them. The text is escaped for a terminal.</value>
	public Action<string>? PreIdentificationLineListener { get; set; }

	private protected override void ValidateRole()
	{
		if (string.IsNullOrEmpty(HostName) || HostKeyVerifier is null || Port is <= 0 or > ushort.MaxValue)
		{
			throw new ArgumentException("A client needs a host name, a port and a host key verifier.");
		}
	}
}
