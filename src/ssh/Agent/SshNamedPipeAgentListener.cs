// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An agent endpoint on a Windows named pipe that only the current user can reach.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshNamedPipeAgentListener : ISshAgentListener
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshNamedPipeAgentListener"/> class, which listens from then on.
	/// </summary>
	/// <param name="pipeName">The name of the pipe; <see langword="null"/> for a name no one else has.</param>
	/// <exception cref="IOException">
	/// Thrown when the pipe cannot be made, for one because the name is taken, or its access cannot be limited to the
	/// current user.
	/// </exception>
	public SshNamedPipeAgentListener(string? pipeName = null) => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Address => string.Empty;

	/// <inheritdoc/>
	public ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
