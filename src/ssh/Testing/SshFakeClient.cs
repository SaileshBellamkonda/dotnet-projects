// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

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
	private const string AUTHENTICATION_SERVICE = "ssh-userauth";

	private readonly ServiceProvider _provider;
	private readonly Lock _gate = new();
	private readonly List<SshMessage> _received = [];
	private SshTransport? _transport;
	private volatile bool _disposed;

	private SshFakeClient()
	{
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Gets what the server sent.</summary>
	/// <value>A copy of every message returned by <see cref="ReceiveAsync"/>, in order.</value>
	public IReadOnlyList<SshMessage> Received
	{
		get
		{
			lock (_gate)
			{
				return [.. _received];
			}
		}
	}

	/// <summary>Connects to a server under test.</summary>
	/// <param name="carrier">The client's end of an in-memory connection, which the client disposes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the client, which the caller disposes.</returns>
	/// <exception cref="SshException">Thrown when the connection ends first, or the server refuses user authentication.</exception>
	public static async ValueTask<SshFakeClient> ConnectAsync(ISshCarrier carrier, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(carrier);
		SshFakeClient client = new();
		bool connected = false;

		try
		{
			// The transport owns the carrier from here on, also when it does not connect.
			client._transport = await SshTransport.ConnectAsync(
				carrier,
				new SshClientTransportOptions
				{
					Registry = client._provider.GetRequiredService<ISshRegistry>(),
					HostName = "fake.invalid",
					HostKeyVerifier = new AnyHostKey(),
				},
				cancellationToken).ConfigureAwait(false);

			await client.RequestAuthenticationAsync(cancellationToken).ConfigureAwait(false);
			connected = true;

			return client;
		}
		finally
		{
			if (!connected)
			{
				await client.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Sends a message.</summary>
	/// <param name="message">The message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the client is disposed.</exception>
	/// <exception cref="SshException">Thrown when the connection has ended.</exception>
	public async ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		try
		{
			await _transport!.SendAsync(message, cancellationToken).ConfigureAwait(false);
		}
		catch (SshException) when (_disposed)
		{
			throw new ObjectDisposedException(nameof(SshFakeClient));
		}
	}

	/// <summary>Waits for the next message of the server.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the client is disposed.</exception>
	/// <exception cref="SshException">Thrown when the connection ends.</exception>
	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		SshMessage message;

		try
		{
			message = await _transport!.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (SshException) when (_disposed)
		{
			throw new ObjectDisposedException(nameof(SshFakeClient));
		}

		// The transport uses the body again for the next message.
		SshMessage kept = new(message.Number, message.Body.ToArray());

		lock (_gate)
		{
			_received.Add(kept);
		}

		return kept;
	}

	/// <summary>Closes the connection. A pending call fails with <see cref="ObjectDisposedException"/>.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public async ValueTask DisposeAsync()
	{
		_disposed = true;

		if (_transport is { } transport)
		{
			await transport.DisposeAsync().ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	private async ValueTask RequestAuthenticationAsync(CancellationToken cancellationToken)
	{
		byte[] request = SshTransportMessages.ServiceRequest(AUTHENTICATION_SERVICE);

		await _transport!.SendAsync(new SshMessage(request[0], request.AsMemory(1)), cancellationToken).ConfigureAwait(false);

		SshMessage answer = await _transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (answer.Number != SshMessageNumbers.SERVICE_ACCEPT)
		{
			throw new SshException("The server did not accept the request for user authentication.");
		}
	}

	private sealed class AnyHostKey : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
