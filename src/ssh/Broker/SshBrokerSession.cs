// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Broker;

/// <summary>What every client of a broker is served with.</summary>
internal sealed class SshBrokerServices
{
	private int _lastChannel;

	public required ISshBrokerTargetResolver Targets { get; init; }

	public required ISshBrokerIdentityCheck Check { get; init; }

	public required SshBrokerSharedConnections Connections { get; init; }

	public required SshBrokerAudit Audit { get; init; }

	public required TimeProvider Clock { get; init; }

	/// <summary>Gets the window a channel gives the server, and the most of its data that is held here.</summary>
	public required int ChannelShare { get; init; }

	public required CancellationToken Stopping { get; init; }

	/// <summary>Gets a number for a channel that no other channel of the broker ever has, or 0 when none is left.</summary>
	public uint NextChannel() => unchecked((uint)Interlocked.Increment(ref _lastChannel));
}

/// <summary>
/// One client of the broker: it checks who it is, reads its messages and answers them. Every number it can name was
/// given to it here, and whatever breaks the protocol or passes a bound closes it.
/// </summary>
/// <remarks>Specification: RFC 4251 section 5; RFC 4254 sections 5 and 6.</remarks>
internal sealed class SshBrokerSession : IAsyncDisposable
{
	private readonly SshBrokerServices _services;
	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The end of RunAsync disposes it.")]
	private readonly Stream _stream;
	private readonly CancellationTokenSource _ending;
	private readonly Lock _gate = new();
	private readonly Dictionary<uint, SshBrokerSessionChannel> _channels = [];
	private readonly HashSet<uint> _given = [];
	private readonly HashSet<Task> _work = [];
	private int _unanswered;
	private int _open;
	private int? _process;

	public SshBrokerSession(SshBrokerServices services, Stream stream)
	{
		_services = services;
		_stream = stream;
		_ending = CancellationTokenSource.CreateLinkedTokenSource(services.Stopping);
	}

	public SshBrokerOutbox Outbox { get; } = new();

	public SshBrokerServices Services => _services;

	public int? Process => _process;

	/// <summary>Serves the client until it or the broker goes.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a client causes closes that client only.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	public async Task RunAsync()
	{
		Task writing = Task.CompletedTask;

		try
		{
			using CancellationTokenSource first = new(SshBrokerProtocol.FirstMessageTime, _services.Clock);
			using CancellationTokenSource firstOrEnd = CancellationTokenSource.CreateLinkedTokenSource(_ending.Token, first.Token);

			if (await CheckAsync(firstOrEnd.Token).ConfigureAwait(false) is not SshBrokerPeer peer)
			{
				return;
			}

			writing = WriteAsync();
			SshBrokerReader reader = new(_stream, _services.Clock, peer.BytesRead);
			SshBrokerMessage? message = await reader.ReadAsync(firstOrEnd.Token).ConfigureAwait(false);

			while (message is SshBrokerMessage arrived)
			{
				Handle(arrived);
				message = await reader.ReadAsync(_ending.Token).ConfigureAwait(false);
			}
		}
		catch (Exception)
		{
			// The client is closed; nothing of a failure is sent to it.
		}
		finally
		{
			await CloseAsync(writing).ConfigureAwait(false);
		}
	}

	/// <summary>Closes the client. It waits for nothing.</summary>
	public void Abort() => _ = _ending.CancelAsync();

	/// <summary>Queues a message, and closes the client when too much waits for it.</summary>
	public void Send(byte[] frame, Action? written = null)
	{
		if (!Outbox.TryAdd(frame, written))
		{
			Abort();
		}
	}

	/// <summary>One CONNECT, OPEN or REQUEST less is waiting.</summary>
	public void Answered() => Interlocked.Decrement(ref _unanswered);

	/// <summary>A connection of this client ended: DISCONNECTED first, then CLOSE for each of its channels.</summary>
	public void Ended(SshBrokerSharedConnection shared, SshDisconnectReason reason)
	{
		Send(SshBrokerProtocol.Frame(SshBrokerProtocol.DISCONNECTED, (ref SshDataWriter writer) =>
		{
			writer.WriteUInt32(shared.Number);
			writer.WriteUInt32((uint)reason);
		}));

		SshBrokerSessionChannel[] channels;

		lock (_gate)
		{
			channels = [.. _channels.Values.Where(channel => channel.Shared == shared)];
		}

		foreach (SshBrokerSessionChannel channel in channels)
		{
			channel.Lose();
		}
	}

	/// <summary>A channel is gone from the client, the server and the connection.</summary>
	public void Released(SshBrokerSharedConnection shared)
	{
		Interlocked.Decrement(ref _open);
		_services.Connections.Release(shared);
	}

	public async ValueTask DisposeAsync()
	{
		await _ending.CancelAsync().ConfigureAwait(false);
		_ending.Dispose();
		Outbox.Dispose();
	}

	/// <summary>Keeps a task of this client, so that the end waits for it.</summary>
	public void Track(Task work)
	{
		lock (_gate)
		{
			_work.RemoveWhere(static task => task.IsCompleted);
			_work.Add(work);
		}
	}

	// A check that fails or throws is a refusal. The refusal is audited before the stream is closed.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A check that fails is a refusal.")]
	private async ValueTask<SshBrokerPeer?> CheckAsync(CancellationToken cancellationToken)
	{
		SshBrokerPeer? peer = null;

		try
		{
			peer = await _services.Check.CheckClientAsync(_stream, cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!_ending.IsCancellationRequested)
		{
			// Refused below.
		}

		_process = peer?.ProcessId;

		if (peer is { IsCurrentUser: true })
		{
			return peer;
		}

		if (!_ending.IsCancellationRequested)
		{
			await _services.Audit.RefusedAsync(_process).ConfigureAwait(false);
		}

		return null;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A client that cannot be written to is closed.")]
	private async Task WriteAsync()
	{
		try
		{
			while (true)
			{
				SshBrokerOutgoing item = await Outbox.TakeAsync(_ending.Token).ConfigureAwait(false);
				byte[] frame = item.Frame ?? item.Late!();

				// In pieces, so that the time is for progress and not for a whole message.
				for (int offset = 0; offset < frame.Length; offset += SshBrokerProtocol.MAXIMUM_DATA)
				{
					using CancellationTokenSource limit = new(SshBrokerProtocol.WriteTime, _services.Clock);
					using CancellationTokenSource both = CancellationTokenSource.CreateLinkedTokenSource(_ending.Token, limit.Token);
					await _stream.WriteAsync(frame.AsMemory(offset, Math.Min(SshBrokerProtocol.MAXIMUM_DATA, frame.Length - offset)), both.Token)
						.ConfigureAwait(false);
				}

				Outbox.Done(item);
			}
		}
		catch (Exception)
		{
			Abort();
		}
	}

	private async Task CloseAsync(Task writing)
	{
		Abort();
		_services.Connections.Leave(this);
		await writing.ConfigureAwait(false);
		await _stream.DisposeAsync().ConfigureAwait(false);

		SshBrokerSessionChannel[] channels;

		lock (_gate)
		{
			channels = [.. _channels.Values];
			_channels.Clear();
		}

		foreach (SshBrokerSessionChannel channel in channels)
		{
			channel.Finish(drain: false);
		}

		// A task that ends can start one more, such as the close of a channel that was still being opened.
		while (true)
		{
			Task[] work;

			lock (_gate)
			{
				work = [.. _work.Where(static task => !task.IsCompleted)];
			}

			if (work.Length == 0)
			{
				return;
			}

			await Task.WhenAll(work).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	// Parses one message and acts on it. It waits for nothing, so that the client is always read.
	private void Handle(SshBrokerMessage message)
	{
		SshDataReader reader = new(message.Fields.Span);

		switch (message.Type)
		{
			case SshBrokerProtocol.CONNECT:
				Connect(ref reader);
				break;
			case SshBrokerProtocol.OPEN:
				Open(ref reader);
				break;
			case SshBrokerProtocol.DATA:
				{
					SshBrokerSessionChannel channel = Channel(reader.ReadUInt32());
					uint dataType = reader.ReadUInt32();
					ReadOnlySpan<byte> data = reader.ReadString();
					SshBrokerProtocol.End(ref reader);
					Require(dataType == 0 && data.Length > 0);
					channel.ReceiveData(data);
					break;
				}

			case SshBrokerProtocol.WINDOW:
				{
					SshBrokerSessionChannel channel = Channel(reader.ReadUInt32());
					uint bytes = reader.ReadUInt32();
					SshBrokerProtocol.End(ref reader);
					channel.ReceiveWindow(bytes);
					break;
				}

			case SshBrokerProtocol.REQUEST:
				{
					SshBrokerSessionChannel channel = Channel(reader.ReadUInt32());
					string name = reader.ReadText();
					bool wantReply = reader.ReadBoolean();
					byte[] data = reader.ReadString().ToArray();
					SshBrokerProtocol.End(ref reader);
					Ask();
					channel.ReceiveRequest(name, wantReply, data);
					break;
				}

			case SshBrokerProtocol.EOF:
				{
					SshBrokerSessionChannel channel = Channel(reader.ReadUInt32());
					SshBrokerProtocol.End(ref reader);
					channel.ReceiveEof();
					break;
				}

			case SshBrokerProtocol.CLOSE:
				{
					uint number = reader.ReadUInt32();
					SshBrokerProtocol.End(ref reader);
					SshBrokerSessionChannel channel = Channel(number);

					// The number is gone: this side has sent CLOSE, or does now.
					lock (_gate)
					{
						_channels.Remove(number);
					}

					channel.ReceiveClose();
					break;
				}

			default:
				throw new InvalidDataException("A message of this type is not sent to a broker.");
		}
	}

	private static void Require(bool holds)
	{
		if (!holds)
		{
			throw new InvalidDataException("A message of the client breaks the protocol.");
		}
	}

	private SshBrokerSessionChannel Channel(uint number)
	{
		lock (_gate)
		{
			return _channels.TryGetValue(number, out SshBrokerSessionChannel? channel)
				? channel
				: throw new InvalidDataException("The client named a channel it was not given.");
		}
	}

	private void Ask() => Require(Interlocked.Increment(ref _unanswered) <= SshBrokerProtocol.MAXIMUM_UNANSWERED);

	private void Connect(ref SshDataReader reader)
	{
		uint request = reader.ReadUInt32();
		string host = reader.ReadText();
		uint port = reader.ReadUInt32();
		string user = reader.ReadText();
		string profile = reader.ReadText();
		string policy = reader.ReadText();
		SshBrokerProtocol.End(ref reader);
		Ask();

		if (!IsField(host, 1, SshBrokerProtocol.MAXIMUM_HOST)
			|| !IsField(user, 1, SshBrokerProtocol.MAXIMUM_USER)
			|| !IsField(profile, 0, SshBrokerProtocol.MAXIMUM_NAME)
			|| !IsField(policy, 0, SshBrokerProtocol.MAXIMUM_NAME)
			|| port is < 1 or > ushort.MaxValue)
		{
			Track(OutOfRangeAsync(request, new SshBrokerTarget
			{
				HostName = Shortened(host),
				Port = port is < 1 or > ushort.MaxValue ? 0 : (int)port,
				UserName = Shortened(user),
				CredentialProfile = Shortened(profile),
				HostKeyPolicy = Shortened(policy),
			}));

			return;
		}

		SshBrokerTarget target = new()
		{
			HostName = host,
			Port = (int)port,
			UserName = user,
			CredentialProfile = profile,
			HostKeyPolicy = policy,
		};
		Track(ConnectAsync(request, target));

		static bool IsField(string value, int least, int most)
		{
			int length = Encoding.UTF8.GetByteCount(value);

			return length >= least && length <= most && !value.Contains('\0', StringComparison.Ordinal) && (least == 0 || !string.IsNullOrWhiteSpace(value));
		}
	}

	private static string Shortened(string value) => value.Length <= SshBrokerProtocol.MAXIMUM_NAME ? value : value[..SshBrokerProtocol.MAXIMUM_NAME];

	private async Task OutOfRangeAsync(uint request, SshBrokerTarget target)
	{
		await Task.Yield();
		await _services.Audit.ConnectAsync(target, SshAuditOutcome.Denied, _process).ConfigureAwait(false);
		Failed(request, SshBrokerProtocol.OUT_OF_RANGE);
	}

	// The fixed phrase of each code; never the text of a failure.
	private void Failed(uint request, uint code, bool open = false) => Send(
		SshBrokerProtocol.Frame(SshBrokerProtocol.FAILED, (ref SshDataWriter writer) =>
		{
			writer.WriteUInt32(request);
			writer.WriteUInt32(code);
			writer.WriteString(open ? "The channel was not opened." : code switch
			{
				SshBrokerProtocol.TARGET_REFUSED => "The target is refused.",
				SshBrokerProtocol.NOT_REACHED => "The server was not reached.",
				SshBrokerProtocol.HOST_KEY_REFUSED => "The host key was refused.",
				SshBrokerProtocol.AUTHENTICATION_FAILED => "Authentication failed.",
				SshBrokerProtocol.TOO_MANY_CONNECTIONS => "The broker holds no more connections.",
				SshBrokerProtocol.OUT_OF_RANGE => "A field of the target is out of range.",
				_ => "The connection could not be given.",
			});
		}),
		Answered);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A resolver that fails refuses the target.")]
	private async Task ConnectAsync(uint request, SshBrokerTarget target)
	{
		await Task.Yield();
		SshConnectionIdentity? identity = null;

		try
		{
			identity = await _services.Targets.ResolveAsync(target, _ending.Token).AsTask().WaitAsync(_ending.Token).ConfigureAwait(false);
		}
		catch (Exception) when (!_ending.IsCancellationRequested)
		{
			// Refused below.
		}
		catch (OperationCanceledException)
		{
			return;
		}

		// What is registered with the client never stands in for what the identity lacks.
		if (identity is not { Credentials: not null, HostTrust: { UnknownKeys: null } })
		{
			await _services.Audit.ConnectAsync(target, SshAuditOutcome.Denied, _process).ConfigureAwait(false);
			Failed(request, SshBrokerProtocol.TARGET_REFUSED);

			return;
		}

		SshBrokerSharedConnection? shared;
		uint failure;

		try
		{
			(shared, failure) = await _services.Connections.JoinAsync(target, identity, _ending.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		// A target a middleware of the broker's client refused is denied; what only went wrong has failed.
		SshAuditOutcome outcome = shared is not null ? SshAuditOutcome.Success
			: failure == SshBrokerProtocol.TARGET_REFUSED ? SshAuditOutcome.Denied
			: SshAuditOutcome.Failure;

		try
		{
			if (!await _services.Audit.ConnectAsync(target, outcome, _process).ConfigureAwait(false))
			{
				Failed(request, SshBrokerProtocol.OTHER_FAILURE);
			}
			else if (shared is null)
			{
				Failed(request, failure);
			}
			else if (!_services.Connections.WhileOpen(shared, () => Connected(request, shared)))
			{
				Failed(request, SshBrokerProtocol.NOT_REACHED);
			}
		}
		finally
		{
			if (shared is not null)
			{
				_services.Connections.Settle(shared);
			}
		}
	}

	private void Connected(uint request, SshBrokerSharedConnection shared)
	{
		if (_ending.IsCancellationRequested)
		{
			return;
		}

		lock (_gate)
		{
			_given.Add(shared.Number);
		}

		shared.Holders.Add(this);
		SshNegotiatedAlgorithms algorithms = shared.Connection!.Algorithms;
		Send(
			SshBrokerProtocol.Frame(SshBrokerProtocol.CONNECTED, (ref SshDataWriter writer) =>
			{
				writer.WriteUInt32(request);
				writer.WriteUInt32(shared.Number);
				writer.WriteString(algorithms.KeyExchange);
				writer.WriteString(algorithms.HostKey);
				writer.WriteString(algorithms.CipherClientToServer);
				writer.WriteString(algorithms.CipherServerToClient);
				writer.WriteString(algorithms.MacClientToServer ?? string.Empty);
				writer.WriteString(algorithms.MacServerToClient ?? string.Empty);
				writer.WriteString(algorithms.CompressionClientToServer);
				writer.WriteString(algorithms.CompressionServerToClient);
			}),
			Answered);
	}

	private void Open(ref SshDataReader reader)
	{
		uint request = reader.ReadUInt32();
		uint connection = reader.ReadUInt32();
		string type = reader.ReadText();
		byte[] data = reader.ReadString().ToArray();
		SshBrokerProtocol.End(ref reader);
		Ask();

		lock (_gate)
		{
			Require(_given.Contains(connection));
		}

		if (type is not (SshBrokerProtocol.SESSION or SshBrokerProtocol.DIRECT_TCPIP))
		{
			Failed(request, (uint)SshChannelOpenFailureReason.UnknownChannelType, open: true);

			return;
		}

		// The message type, the type name, the sender's number, the window, the packet size and the open data.
		if (1 + sizeof(uint) + type.Length + (3 * sizeof(uint)) + data.Length > SshBrokerProtocol.MAXIMUM_SSH_PAYLOAD)
		{
			Failed(request, (uint)SshChannelOpenFailureReason.AdministrativelyProhibited, open: true);

			return;
		}

		string? destination = null;

		if (type == SshBrokerProtocol.SESSION)
		{
			Require(data.Length == 0);
		}
		else
		{
			// RFC 4254 section 7.2: the host and port to reach, then the address and port of the originator.
			SshDataReader open = new(data);
			string host = open.ReadText();
			uint port = open.ReadUInt32();
			open.ReadText();
			open.ReadUInt32();
			SshBrokerProtocol.End(ref open);
			destination = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{host}:{port}");
		}

		if (Volatile.Read(ref _open) >= SshBrokerProtocol.MAXIMUM_CLIENT_CHANNELS)
		{
			Failed(request, (uint)SshChannelOpenFailureReason.ResourceShortage, open: true);

			return;
		}

		if (_services.Connections.Reserve(connection, out uint failure) is not SshBrokerSharedConnection shared)
		{
			Failed(request, failure, open: true);

			return;
		}

		Interlocked.Increment(ref _open);
		Track(OpenAsync(request, shared, type, data, destination));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the open fails with, the client is told a code.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The channel is released by its own end.")]
	private async Task OpenAsync(uint request, SshBrokerSharedConnection shared, string type, byte[] data, string? destination)
	{
		await Task.Yield();
		SshBrokerSessionChannel? channel = null;
		SshChannelOpenFailureReason failure = SshChannelOpenFailureReason.ConnectFailed;

		try
		{
			uint number = _services.NextChannel();

			if (number == 0)
			{
				failure = SshChannelOpenFailureReason.ResourceShortage;
			}
			else if (!await _services.Connections.IsStillTrustedAsync(shared, _ending.Token).ConfigureAwait(false))
			{
				failure = SshChannelOpenFailureReason.ConnectFailed;
			}
			else if (destination is not null
				&& !await _services.Audit.AskedAsync(shared.Target, _process, SshAuditEventTypes.FORWARDING, type, destination, _ending.Token)
					.ConfigureAwait(false))
			{
				failure = SshChannelOpenFailureReason.AdministrativelyProhibited;
			}
			else
			{
				channel = new SshBrokerSessionChannel(this, shared, number, type);
				await channel.OpenAsync(data, _ending.Token).ConfigureAwait(false);
			}
		}
		catch (SshChannelOpenException refused)
		{
			failure = refused.FailureReason;

			// The event that allowed it came before the middleware of the broker's client was asked.
			if (refused.InnerException is SshClientMiddlewareRefusedException)
			{
				_ = await _services.Audit.DeniedAsync(
					shared.Target,
					_process,
					destination is null ? SshAuditEventTypes.CHANNEL : SshAuditEventTypes.FORWARDING,
					destination is null ? null : type,
					destination ?? type,
					CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception)
		{
			// Told as not reached.
		}

		if (channel is { IsOpen: true })
		{
			// Carrying starts before the client can know the number, so that nothing it sends finds the channel unready.
			channel.Start();
			bool added = _services.Connections.WhileOpen(shared, () =>
			{
				lock (_gate)
				{
					_channels.Add(channel.Number, channel);
				}

				Send(
					SshBrokerProtocol.Frame(SshBrokerProtocol.OPENED, (ref SshDataWriter writer) =>
					{
						writer.WriteUInt32(request);
						writer.WriteUInt32(channel.Number);
					}),
					Answered);
				channel.Announce();
			});

			// The connection may have ended, or the client gone after the end looked for channels.
			if (!added || _ending.IsCancellationRequested)
			{
				channel.Finish(drain: false);
			}

			if (!added)
			{
				Failed(request, (uint)failure, open: true);
			}

			return;
		}

		if (channel is not null)
		{
			await channel.DisposeAsync().ConfigureAwait(false);
		}

		Released(shared);
		Failed(request, (uint)failure, open: true);
	}
}
