// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Reaches an agent over a Windows named pipe.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 section 6.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshNamedPipeAgentConnector : ISshAgentConnector
{
	/// <summary>Initializes a new instance of the <see cref="SshNamedPipeAgentConnector"/> class.</summary>
	/// <param name="path">The path of the pipe, such as <c>\\.\pipe\name</c>.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is not the path of a pipe.</exception>
	public SshNamedPipeAgentConnector(string path) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
