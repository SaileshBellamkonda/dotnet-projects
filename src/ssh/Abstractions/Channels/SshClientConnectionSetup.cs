// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// What a client hook is told of a connection.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[Experimental("GBSSH007", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/host-key-rotation.html")]
public sealed class SshClientConnectionSetup
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it, the name its host key was judged for.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port.</summary>
	/// <value>The port its host key was judged for.</value>
	public required int Port { get; init; }

	/// <summary>Gets the host key of the first key exchange.</summary>
	/// <value>
	/// What the server presented, a certificate included, or <see langword="null"/> when the exchange had none.
	/// </value>
	public required SshPublicKey? HostKey { get; init; }

	/// <summary>Gets a value that indicates whether the verifier trusted the host key.</summary>
	/// <value><see langword="false"/> when the verifier did not know it and the policy for unknown keys accepted it.</value>
	public required bool IsHostKeyTrustedByVerifier { get; init; }
}
