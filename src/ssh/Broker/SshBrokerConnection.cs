// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// A connection whose channels the broker carries over one endpoint. Whatever the broker sends that it may not send
/// closes the endpoint.
/// </summary>
/// <remarks>Specification: RFC 4254 section 5.</remarks>
internal sealed class SshBrokerConnection : ISshConnection
{
	private const int DEFAULT_WINDOW = 256 * 1024;

	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "DisposeAsync and the end of the reading dispose it.")]
	private readonly Stream _stream;
	private readonly uint _number;
	private readonly Lock _gate = new();

	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "A write can still wait for it; it has no wait handle to release.")]
	private readonly SemaphoreSlim _sending = new(1);
	private readonly Dictionary<uint, SshBrokerChannel> _channels = [];
	private readonly Dictionary<uint, PendingOpen> _opening = [];
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private SshDisconnectedException? _ended;
	private uint _request;
	private int _disposed;

	public SshBrokerConnection(Stream stream, SshBrokerReader reader, uint number, string userName, SshNegotiatedAlgorithms algorithms)
	{
		_stream = stream;
		_number = number;
		UserName = userName;
		Algorithms = algorithms;
		_ = Task.Run(() => ReadAsync(reader));
	}

	public bool IsServer => false;

	public string? UserName { get; }

	public ReadOnlyMemory<byte> SessionId => ReadOnlyMemory<byte>.Empty;

	public SshNegotiatedAlgorithms Algorithms { get; }

	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

	public Task Closed => _closed.Task;

	public async ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(channelType);
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		cancellationToken.ThrowIfCancellationRequested();
		ReadOnlyMemory<byte> data = options?.Data ?? default;

		if (data.Length > SshBrokerProtocol.MAXIMUM_SSH_PAYLOAD || channelType.Length > SshBrokerProtocol.MAXIMUM_NAME)
		{
			throw new SshChannelOpenException("The open is too large.");
		}

		PendingOpen open = new(channelType, Math.Max(1, options?.WindowSize ?? DEFAULT_WINDOW), options?.RequestHandlers ?? []);
		uint request;

		lock (_gate)
		{
			ThrowIfEnded();
			request = ++_request;
			_opening.Add(request, open);
		}

		bool sent = false;

		try
		{
			await SendAsync(
				() =>
				{
					sent = true;

					return SshBrokerProtocol.Frame(SshBrokerProtocol.OPEN, (ref SshDataWriter writer) =>
					{
						writer.WriteUInt32(request);
						writer.WriteUInt32(_number);
						writer.WriteString(channelType);
						writer.WriteString(data.Span);
					});
				},
				cancellationToken).ConfigureAwait(false);

			return await open.Opened.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			if (sent)
			{
				// A channel that opens after the caller stopped waiting is closed again.
				_ = CloseLateAsync(open.Opened.Task);
			}
			else
			{
				lock (_gate)
				{
					_opening.Remove(request);
				}
			}

			throw;
		}

		static async Task CloseLateAsync(Task<SshBrokerChannel> opening)
		{
			await ((Task)opening).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

			if (opening.IsCompletedSuccessfully)
			{
				SshBrokerChannel late = await opening.ConfigureAwait(false);
				await late.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	public ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("A shared connection sends no global request.");

	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("A shared connection exchanges no keys on request.");

	// Only this handle ends: the connection is shared.
	public ValueTask DisconnectAsync(
		SshDisconnectReason reason = SshDisconnectReason.ByApplication,
		string? description = null,
		CancellationToken cancellationToken = default) => DisposeAsync();

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		SshBrokerChannel[] channels;

		lock (_gate)
		{
			channels = [.. _channels.Values];
		}

		foreach (SshBrokerChannel channel in channels)
		{
			await channel.DisposeAsync().ConfigureAwait(false);
		}

		End(SshDisconnectReason.ByApplication, byPeer: false);
		await _stream.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Writes what <paramref name="make"/> gives, in the order of the calls. It is asked under the writing turn, so that a
	/// message that may no longer be sent is not.
	/// </summary>
	public async ValueTask SendAsync(Func<byte[]?> make, CancellationToken cancellationToken)
	{
		await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			if (make() is byte[] frame)
			{
				// Not cancelled: a message written in part would break the endpoint for every channel.
				await _stream.WriteAsync(frame, CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			End(SshDisconnectReason.ConnectionLost, byPeer: true);

			throw Ended();
		}
		finally
		{
			_sending.Release();
		}
	}

	private SshDisconnectedException Ended()
	{
		lock (_gate)
		{
			return _ended!;
		}
	}

	// The caller holds the lock.
	private void ThrowIfEnded()
	{
		if (_ended is not null)
		{
			throw _ended;
		}
	}

	private static SshDisconnectedException Lost(SshDisconnectReason reason, bool byPeer) => new("The shared connection ended.")
	{
		DisconnectReason = reason,
		Disconnect = new SshDisconnect { Reason = reason, SentByPeer = byPeer },
	};

	// The endpoint is gone: every channel fails, and nothing is tried again.
	private void End(SshDisconnectReason reason, bool byPeer)
	{
		SshBrokerChannel[] channels;
		PendingOpen[] opening;
		SshDisconnectedException ended;

		lock (_gate)
		{
			ended = _ended ??= Lost(reason, byPeer);
			channels = [.. _channels.Values];
			opening = [.. _opening.Values];
			_channels.Clear();
			_opening.Clear();
		}

		foreach (SshBrokerChannel channel in channels)
		{
			channel.Lose(ended, gone: true);
		}

		foreach (PendingOpen open in opening)
		{
			open.Opened.TrySetException(ended);
		}

		_closed.TrySetResult();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever fails, the endpoint is closed and the connection lost.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async Task ReadAsync(SshBrokerReader reader)
	{
		try
		{
			while (await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false) is SshBrokerMessage message)
			{
				await HandleAsync(message).ConfigureAwait(false);
			}
		}
		catch (Exception)
		{
			// The endpoint is closed below.
		}

		End(SshDisconnectReason.ConnectionLost, byPeer: true);
		await _stream.DisposeAsync().ConfigureAwait(false);
	}

	private ValueTask HandleAsync(SshBrokerMessage message)
	{
		SshDataReader reader = new(message.Fields.Span);
		uint first = reader.ReadUInt32();

		switch (message.Type)
		{
			case SshBrokerProtocol.OPENED:
				{
					uint number = reader.ReadUInt32();
					SshBrokerProtocol.End(ref reader);

					return OpenedAsync(first, number);
				}

			case SshBrokerProtocol.FAILED:
				{
					uint code = reader.ReadUInt32();
					Failed(first, code);

					return ValueTask.CompletedTask;
				}

			case SshBrokerProtocol.DATA:
				{
					uint dataType = reader.ReadUInt32();
					byte[] data = reader.ReadString().ToArray();
					SshBrokerProtocol.End(ref reader);
					Require(dataType is 0 or SshExtendedDataTypes.STANDARD_ERROR && data.Length > 0);
					Channel(first).Receive(dataType, data);

					return ValueTask.CompletedTask;
				}

			case SshBrokerProtocol.WINDOW:
				{
					uint bytes = reader.ReadUInt32();
					SshBrokerProtocol.End(ref reader);
					Channel(first).ReceiveWindow(bytes);

					return ValueTask.CompletedTask;
				}

			case SshBrokerProtocol.REQUEST:
				{
					string name = reader.ReadText();
					bool wantReply = reader.ReadBoolean();
					byte[] data = reader.ReadString().ToArray();
					SshBrokerProtocol.End(ref reader);

					// A request of the server never asks a client for a reply, and only these three are passed on.
					Require(!wantReply && name is SshSessionRequestNames.EXIT_STATUS or SshSessionRequestNames.EXIT_SIGNAL or SshBrokerProtocol.XON_XOFF);
					Channel(first).ReceiveRequest(name, data);

					return ValueTask.CompletedTask;
				}

			case SshBrokerProtocol.REPLY:
				{
					bool succeeded = reader.ReadBoolean();
					SshBrokerProtocol.End(ref reader);
					Channel(first).ReceiveReply(succeeded);

					return ValueTask.CompletedTask;
				}

			case SshBrokerProtocol.EOF:
				SshBrokerProtocol.End(ref reader);
				Channel(first).ReceiveEof();

				return ValueTask.CompletedTask;

			case SshBrokerProtocol.CLOSE:
				{
					SshBrokerProtocol.End(ref reader);
					SshBrokerChannel channel = Channel(first);

					lock (_gate)
					{
						_channels.Remove(first);
					}

					return channel.ReceiveCloseAsync();
				}

			case SshBrokerProtocol.DISCONNECTED:
				{
					uint reason = reader.ReadUInt32();
					SshBrokerProtocol.End(ref reader);
					Require(first == _number);
					Disconnected((SshDisconnectReason)reason);

					return ValueTask.CompletedTask;
				}

			default:
				throw new InvalidDataException("A message of this type is not sent to a client.");
		}
	}

	private static void Require(bool holds)
	{
		if (!holds)
		{
			throw new InvalidDataException("A message of the broker breaks the protocol.");
		}
	}

	private SshBrokerChannel Channel(uint number)
	{
		lock (_gate)
		{
			return _channels.TryGetValue(number, out SshBrokerChannel? channel)
				? channel
				: throw new InvalidDataException("The broker named a channel it did not give.");
		}
	}

	private PendingOpen Opening(uint request)
	{
		lock (_gate)
		{
			return _opening.Remove(request, out PendingOpen? open)
				? open
				: throw new InvalidDataException("The broker answered an open that was not asked for.");
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller of the open owns the channel.")]
	private async ValueTask OpenedAsync(uint request, uint number)
	{
		PendingOpen open = Opening(request);
		SshBrokerChannel channel = new(this, number, open.Type, open.Window, open.Handlers);

		lock (_gate)
		{
			Require(_channels.TryAdd(number, channel));
		}

		await channel.GrantAsync(open.Window).ConfigureAwait(false);
		open.Opened.TrySetResult(channel);
	}

	private void Failed(uint request, uint code)
	{
		PendingOpen open = Opening(request);
		SshDisconnectedException? ended;

		lock (_gate)
		{
			ended = _ended;
		}

		open.Opened.TrySetException((Exception?)ended ?? new SshChannelOpenException("The broker did not open the channel.")
		{
			FailureReason = (SshChannelOpenFailureReason)code,
		});
	}

	// The server's connection ended. A CLOSE follows for each channel.
	private void Disconnected(SshDisconnectReason reason)
	{
		SshBrokerChannel[] channels;
		SshDisconnectedException ended;

		lock (_gate)
		{
			ended = _ended ??= Lost(reason == default ? SshDisconnectReason.ConnectionLost : reason, byPeer: true);
			channels = [.. _channels.Values];
		}

		foreach (SshBrokerChannel channel in channels)
		{
			channel.Lose(ended, gone: false);
		}

		_closed.TrySetResult();
	}

	private sealed class PendingOpen(string type, uint window, IReadOnlyList<ISshChannelRequestHandler> handlers)
	{
		public string Type => type;

		public uint Window => window;

		public IReadOnlyList<ISshChannelRequestHandler> Handlers => handlers;

		public TaskCompletionSource<SshBrokerChannel> Opened { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
