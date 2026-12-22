// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Reaches an agent over a Unix domain socket.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 section 6.
/// </para>
/// </remarks>
public sealed class SshUnixAgentConnector : ISshAgentConnector
{
	/// <summary>Initializes a new instance of the <see cref="SshUnixAgentConnector"/> class.</summary>
	/// <param name="path">The path of the socket, usually the value of <c>SSH_AUTH_SOCK</c>.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty.</exception>
	public SshUnixAgentConnector(string path) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
