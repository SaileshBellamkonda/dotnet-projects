// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing;

/// <summary>A client that sends the messages a test gives it, for tests of a server.</summary>
/// <remarks>
/// <para>
/// It runs the key exchange and asks for user authentication, then sends nothing on its own. It accepts any host key,
/// which is right for a test of a server only.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshFakeClient : IAsyncDisposable
{
	private SshFakeClient()
	{
	}

	/// <summary>Gets what the server sent.</summary>
	/// <value>Every message returned by <see cref="ReceiveAsync"/>, in order.</value>
	public IReadOnlyList<SshMessage> Received { get; } = [];

	/// <summary>Connects to a server under test.</summary>
	/// <param name="carrier">The client's end of an in-memory connection, which the client disposes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the client, which the caller disposes.</returns>
	public static ValueTask<SshFakeClient> ConnectAsync(ISshCarrier carrier, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <summary>Sends a message.</summary>
	/// <param name="message">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Waits for the next message of the server.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message.</returns>
	/// <exception cref="SshException">Thrown when the connection ends.</exception>
	public ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Closes the connection. A pending call fails with <see cref="SshException"/> or <see cref="ObjectDisposedException"/>.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
#pragma warning disable CA1065 // Unimplemented, like every member here.
	public ValueTask DisposeAsync() => throw new NotImplementedException();
#pragma warning restore CA1065
}
