// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// What a server hook is told of a connection.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public sealed class SshServerConnectionSetup
{
	/// <summary>Gets the public host keys of the connection.</summary>
	/// <value>Those the server had when the connection was accepted, certificates included.</value>
	public required IReadOnlyList<SshPublicKey> HostKeys { get; init; }

	/// <summary>Gets what proves that the server holds those keys.</summary>
	/// <value>It serves this connection, once somebody has logged in.</value>
	public required ISshHostKeyProver Prover { get; init; }
}
