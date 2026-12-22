// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The endpoint at which an agent accepts connections.
/// </summary>
/// <remarks>
/// <para>
/// An implementation limits who can reach it to the owner of the agent. Disposing it stops the accepting and removes
/// what it created.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 6 and 10.
/// </para>
/// </remarks>
public interface ISshAgentListener : IAsyncDisposable
{
	/// <summary>Gets where clients reach the endpoint.</summary>
	/// <value>The path of a socket or of a pipe, the text that <c>SSH_AUTH_SOCK</c> holds.</value>
	string Address { get; }

	/// <summary>Waits for the next connection.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the connection, which the caller owns and disposes.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed, before or during the wait.</exception>
	ValueTask<ISshDuplex> AcceptAsync(CancellationToken cancellationToken = default);
}
