// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Reaches an agent, over a Unix socket, a named pipe or whatever an implementation uses.
/// </summary>
/// <remarks>
/// <para>
/// Each connection carries its own requests and replies. An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 9987 section 6.
/// </para>
/// </remarks>
public interface ISshAgentConnector
{
	/// <summary>Opens a connection to the agent.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="IOException">Thrown when the agent cannot be reached.</exception>
	ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default);
}
