// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>What the server side of a transport is set up with.</summary>
/// <remarks>Specification: RFC 4253 sections 4 to 11.</remarks>
public sealed class SshServerTransportOptions : SshTransportOptions
{
	/// <summary>Gets or sets the signers of the host keys.</summary>
	/// <value>Required, at least one.</value>
	public required IReadOnlyList<ISshSigner> HostKeys { get; set; }

	/// <summary>Gets or sets the services the server provides.</summary>
	/// <value><c>ssh-userauth</c> by default.</value>
	public IReadOnlyList<string> Services { get; set; } = ["ssh-userauth"];

	/// <summary>Gets or sets what decides whether a provided service is permitted on this connection.</summary>
	/// <value><see langword="null"/> permits every provided service.</value>
	public Func<string, bool>? ServicePolicy { get; set; }

	/// <summary>Gets or sets lines sent before the identification.</summary>
	/// <value>None by default. A line cannot start with <c>SSH-</c>.</value>
	public IReadOnlyList<string> PreIdentificationLines { get; set; } = [];
}
