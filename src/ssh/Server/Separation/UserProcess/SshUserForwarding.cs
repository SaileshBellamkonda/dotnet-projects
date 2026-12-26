// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>The sockets of the process of a logged-in account: it connects and listens where the server says.</summary>
/// <remarks>
/// <para>
/// It runs the registered connectors and listener factories, so that a socket belongs to the account and the system
/// refuses what the account may not do, such as a port below 1024. It decides nothing: the server has judged the target
/// before it asks. <see cref="Take"/> never waits, so that a socket that is slow holds up nothing else.
/// </para>
/// <para>Specification: RFC 4254 sections 7.1 and 7.2.</para>
/// </remarks>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A connector or listener of a consumer that fails ends its own forwarding only.")]
internal sealed class SshUserForwarding(IServiceProvider services, string? name, SshUserLink link) : IAsyncDisposable
{
	// How long what was sent for a connection that is closed still has to reach its socket.
	private static readonly TimeSpan DrainTime = TimeSpan.FromSeconds(5);

	private readonly ConcurrentDictionary<uint, Socket> _sockets = new();
	private readonly ConcurrentDictionary<uint, Listener> _listeners = new();
	private readonly ConcurrentDictionary<Task, byte> _work = new();
	private readonly CancellationTokenSource _closing = new();

	/// <summary>Takes a frame of the sockets; <see langword="false"/> for any other.</summary>
	/// <exception cref="IOException">Thrown when the frame is not as written.</exception>
	public bool Take(SshUserFrame kind, uint id, byte[] fields)
	{
		switch (kind)
		{
			case SshUserFrame.Connect:
				(string protocol, string host, int port) = SshUserLink.Parse(fields, ReadEndpoint);
				Socket connecting = Add(id);
				Track(ConnectAsync(id, connecting, protocol, new SshForwardingEndpoint(host, port)));

				return true;
			case SshUserFrame.Listen:
				(string listening, string address, int listenPort) = SshUserLink.Parse(fields, ReadEndpoint);
				Listener listener = new();

				if (!_listeners.TryAdd(id, listener))
				{
					throw SshUserLink.Malformed();
				}

				Track(ListenAsync(id, listener, listening, new SshForwardingEndpoint(address, listenPort)));

				return true;
			case SshUserFrame.Accept:
				uint from = SshUserLink.Parse(fields, static reader => reader.ReadUInt32());
				Track(AcceptAsync(id, Add(id), from));

				return true;
			case SshUserFrame.Unlisten:
				if (_listeners.TryGetValue(id, out Listener? gone))
				{
					Track(CancelAsync(gone.Stopped));
				}

				return true;
			case SshUserFrame.StreamData or SshUserFrame.StreamEnd or SshUserFrame.StreamCredit:
				// What is on its way for one that ended here is dropped.
				if (_sockets.TryGetValue(id, out Socket? socket))
				{
					socket.End.Receive(kind, fields);
				}

				return true;
			case SshUserFrame.StreamClose:
				if (_sockets.TryGetValue(id, out Socket? closed))
				{
					closed.End.CompleteReads();
					closed.Stopped.CancelAfter(DrainTime);
				}

				return true;
			default:
				return false;
		}
	}

	public async ValueTask DisposeAsync()
	{
		await CancelAsync(_closing).ConfigureAwait(false);

		foreach (Socket socket in _sockets.Values)
		{
			socket.End.Fail();
		}

		await Task.WhenAll(_work.Keys).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_closing.Dispose();
	}

	private static (string Protocol, string Address, int Port) ReadEndpoint(BinaryReader reader) =>
		(reader.ReadString(), reader.ReadString(), reader.ReadInt32());

	private static async Task CancelAsync(CancellationTokenSource source)
	{
		try
		{
			await source.CancelAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// What a consumer registered on the token threw.
		}
	}

	private static async Task DisposeQuietlyAsync(IAsyncDisposable resource)
	{
		try
		{
			await resource.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Left.
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed of when the connection it carries ends.")]
	private Socket Add(uint id)
	{
		Socket socket = new(new SshUserStreamEnd(link, id), CancellationTokenSource.CreateLinkedTokenSource(_closing.Token));

		return _sockets.TryAdd(id, socket) ? socket : throw SshUserLink.Malformed();
	}

	private void Track(Task task)
	{
		_ = _work.TryAdd(task, 0);
		_ = task.ContinueWith(
			finished => _work.TryRemove(finished, out _),
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	private async Task AnswerAsync(uint id, bool done, SshForwardingEndpoint? endpoint)
	{
		try
		{
			await link.SendAsync(SshUserFrame.Opened, id, writer =>
			{
				writer.Write(done);
				writer.Write(endpoint?.Address ?? "");
				writer.Write(endpoint?.Port ?? 0);
			}).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// The server is gone; the end of the process closes everything.
		}
	}

	private async Task ConnectAsync(uint id, Socket socket, string protocolName, SshForwardingEndpoint target)
	{
		// Off the loop that reads, before anything of a connector runs.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		ISshForwardedConnection? connection = null;

		try
		{
			ISshForwardingConnector? connector = SshServerSettings.Serving<ISshForwardingConnector>(services, name)
				.LastOrDefault(item => item.ProtocolName == protocolName);

			if (connector is not null)
			{
				connection = await connector.ConnectAsync(target, socket.Stopped.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Not reached.
		}

		await CarryAsync(id, socket, connection, originator: null).ConfigureAwait(false);
	}

	private async Task ListenAsync(uint id, Listener listener, string protocolName, SshForwardingEndpoint binding)
	{
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		ISshForwardingListener? listening = null;

		try
		{
			ISshForwardingListenerFactory? factory = SshServerSettings.Serving<ISshForwardingListenerFactory>(services, name)
				.LastOrDefault(item => item.ProtocolName == protocolName);

			if (factory is not null)
			{
				listening = await factory.ListenAsync(binding, listener.Stopped.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// It does not listen.
		}

		if (listening is null)
		{
			_ = listener.Ready.TrySetResult(null);
			_ = _listeners.TryRemove(id, out _);
			await AnswerAsync(id, done: false, endpoint: null).ConfigureAwait(false);

			return;
		}

		_ = listener.Ready.TrySetResult(listening);
		await AnswerAsync(id, done: true, listening.Binding).ConfigureAwait(false);

		using (CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(listener.Stopped.Token, _closing.Token))
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, either.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		// An accept that waits ends with the token or with this.
		await CancelAsync(listener.Stopped).ConfigureAwait(false);
		_ = _listeners.TryRemove(id, out _);
		await DisposeQuietlyAsync(listening).ConfigureAwait(false);
	}

	private async Task AcceptAsync(uint id, Socket socket, uint from)
	{
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
		ISshForwardedConnection? connection = null;

		try
		{
			if (_listeners.TryGetValue(from, out Listener? listener)
				&& await listener.Ready.Task.ConfigureAwait(false) is { } listening)
			{
				using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(listener.Stopped.Token, socket.Stopped.Token);
				connection = await listening.AcceptAsync(either.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Nothing more is accepted.
		}

		await CarryAsync(id, socket, connection, connection?.Originator).ConfigureAwait(false);
	}

	// Says whether there is a connection, and moves its bytes until both directions ended or the server closed it.
	private async Task CarryAsync(uint id, Socket socket, ISshForwardedConnection? connection, SshForwardingEndpoint? originator)
	{
		try
		{
			await AnswerAsync(id, connection is not null, originator).ConfigureAwait(false);

			if (connection is not null)
			{
				CancellationToken stopped = socket.Stopped.Token;
				await Task.WhenAll(
					ToServerAsync(connection, socket, stopped),
					ToSocketAsync(connection, socket, stopped)).ConfigureAwait(false);
			}
		}
		finally
		{
			if (connection is not null)
			{
				await DisposeQuietlyAsync(connection).ConfigureAwait(false);
			}

			_ = _sockets.TryRemove(id, out _);
			await socket.End.DisposeAsync().ConfigureAwait(false);
			socket.Stopped.Dispose();
		}
	}

	private static async Task ToServerAsync(ISshForwardedConnection connection, Socket socket, CancellationToken cancellationToken)
	{
		try
		{
			await connection.Stream.CopyToAsync(socket.End, SshUserLink.BLOCK, cancellationToken).ConfigureAwait(false);
			await socket.End.CompleteWritesAsync().ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			await socket.End.CompleteWritesAsync().ConfigureAwait(false);
		}
	}

	private static async Task ToSocketAsync(ISshForwardedConnection connection, Socket socket, CancellationToken cancellationToken)
	{
		try
		{
			await socket.End.CopyToAsync(connection.Stream, SshUserLink.BLOCK, cancellationToken).ConfigureAwait(false);
			await connection.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// A socket that takes no more ends both directions.
			await CancelAsync(socket.Stopped).ConfigureAwait(false);
		}
	}

	private sealed record Socket(SshUserStreamEnd End, CancellationTokenSource Stopped);

	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The source has no timer and no wait handle.")]
	private sealed class Listener
	{
		public CancellationTokenSource Stopped { get; } = new();

		public TaskCompletionSource<ISshForwardingListener?> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
