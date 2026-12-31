// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Protocol;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

/// <summary>
/// The monitor's side of one connection after the hello: it takes each request of the network process through the gate
/// and runs it on the authority.
/// </summary>
/// <remarks>
/// <para>
/// The network process is taken to be hostile. Nothing it says decides anything: the monitor holds the session
/// identifier, the server's identification, the offer of algorithms and the policies, and verifies every proof itself.
/// </para>
/// <para>
/// The read loop starts what takes long and does not wait for it: the key exchange and the authentication run beside it,
/// each with one request outstanding, and other slow operations are bounded in number.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed partial class SshMonitorDispatcher : IDisposable
{
	// The slow operations that may run beside the key exchange and the authentication.
	private const int MAXIMUM_OPERATIONS = 8;

	// How long the last message may take a process that does not read.
	private static readonly TimeSpan FarewellTime = TimeSpan.FromSeconds(10);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The caller owns it.")]
	private readonly Stream _channel;
	private readonly SshMonitorStateMachine _states;
	private readonly SshMonitorGate _gate;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The caller owns it.")]
	private readonly ISshServerAuthority _authority;
	private readonly ReadOnlyMemory<byte> _identification;
	private readonly SshServerConnection? _host;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposing it would disconnect; it holds nothing.")]
	private readonly SshMonitorConnection _connection;
	private readonly SemaphoreSlim _writing = new(1, 1);
	private readonly CancellationTokenSource _ending = new();
	private readonly CancellationToken _endingToken;
	private readonly CancellationTokenSource _exchanged = new();
	private readonly TimeSpan _handshakeTimeout;
	private readonly TimeProvider _time;
	private readonly List<Task> _work = [];
	private int _operations;
	private SshDisconnectReason? _reason;
	private volatile bool _networkGone;

	/// <summary>Initializes a new instance of the <see cref="SshMonitorDispatcher"/> class.</summary>
	/// <param name="channel">The channel of the network process, which the caller owns.</param>
	/// <param name="states">The states of the connection, the hello taken.</param>
	/// <param name="gate">The gate over <paramref name="states"/>.</param>
	/// <param name="authority">What decides, which the caller owns.</param>
	/// <param name="identification">The identification string of the server, without the line end.</param>
	/// <param name="handshakeTimeout">How long the first key exchange may take, from the start of <see cref="RunAsync"/>.</param>
	/// <param name="time">The clock of that limit.</param>
	/// <param name="host">
	/// What the server runs with, for sessions, forwarding and authorization, which <paramref name="authority"/> serves; it
	/// takes that authority as its own. Without it those are refused.
	/// </param>
	public SshMonitorDispatcher(
		Stream channel,
		SshMonitorStateMachine states,
		SshMonitorGate gate,
		ISshServerAuthority authority,
		ReadOnlyMemory<byte> identification,
		TimeSpan handshakeTimeout,
		TimeProvider time,
		SshServerConnection? host = null)
	{
		ArgumentNullException.ThrowIfNull(channel);
		ArgumentNullException.ThrowIfNull(states);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(authority);
		ArgumentNullException.ThrowIfNull(time);
		_handshakeTimeout = handshakeTimeout;
		_time = time;
		_channel = channel;
		_states = states;
		_gate = gate;
		_authority = authority;
		_identification = identification;
		_host = host;
		host?.Hold(authority);
		_endingToken = _ending.Token;
		_connection = new SshMonitorConnection(
			() => _user?.UserName,
			() => _authority.SessionId,
			() => (_authority as SshInProcessAuthority)?.Algorithms ?? throw new InvalidOperationException("No algorithms are agreed."),
			DisconnectAsync,
			SendGlobalRequestAsync,
			_closed.Task,
			() => _networkGone,
			DropAsync,
			_host);
	}

	/// <summary>Gets what stands for the connection in the server's process.</summary>
	public ISshConnection Connection => _connection;

	/// <summary>Gets or sets what is told of the login, once, before the network process learns of it.</summary>
	public Action<SshAuthenticatedUser>? LoggedIn { get; set; }

	/// <summary>Gets or sets what ends the network process at once.</summary>
	public Action? Kill { get; set; }

	/// <summary>Gets why the network process said the connection ended.</summary>
	/// <value><see langword="null"/> when it did not say, or named a reason that is not one to end a connection with.</value>
	public SshDisconnectReason? EndedBy { get; private set; }

	/// <summary>Gets whether the network process said that it leaves.</summary>
	/// <value><see langword="false"/> while it serves, and for one that only stopped talking.</value>
	public bool Left { get; private set; }

	/// <summary>Gets why the monitor ended the connection: what it decided, or the protocol the process broke.</summary>
	/// <value><see langword="null"/> when the monitor did not end it.</value>
	public SshDisconnectReason? Reason => _reason
		?? (_gate.Violation is not (SshMonitorViolation.None or SshMonitorViolation.ChannelFailed)
			? SshDisconnectReason.ProtocolError
			: null);

	/// <summary>Has the network process disconnect the client and reads nothing more; also before <see cref="RunAsync"/>.</summary>
	/// <param name="reason">Why.</param>
	/// <param name="description">What the client is told.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the process was told.</returns>
	public ValueTask StopAsync(SshDisconnectReason reason, string? description) => DisconnectAsync(reason, description ?? "");

	/// <summary>Serves the connection until the process leaves, breaks the protocol or is told to disconnect.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the operation. It may be called once.</returns>
	/// <remarks>The authority is closed when it returns.</remarks>
	public async Task RunAsync(CancellationToken cancellationToken = default)
	{
		using CancellationTokenRegistration stop = cancellationToken.Register(_ending.Cancel);
		CancellationToken ending = _ending.Token;
		Task expiry = ExpireAsync(ending);

		try
		{
			while (await _gate.ReceiveAsync(_channel, ending).ConfigureAwait(false) is { } request)
			{
				if (!await DispatchAsync(request, ending).ConfigureAwait(false))
				{
					break;
				}
			}
		}
		catch (OperationCanceledException) when (ending.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			// The monitor closed the connection itself, and reads no more.
		}
		catch (IOException)
		{
			// The process is gone.
		}
		finally
		{
			// Before the channels close, so that a session knows whether its connection was lost.
			_networkGone = true;
			_host?.NetworkEnded(keepLoss: Reason is null || Left);
			_states.Close();
			_authority.Close();
			await _ending.CancelAsync().ConfigureAwait(false);
			EndConversation();
			EndStreams();
			EndRequests();

			// First, so that nothing more is accepted while the work is waited for.
			if (_listened && _user is not null)
			{
				await _authority.Listeners.DisposeAsync().AsTask().WaitAsync(FarewellTime, CancellationToken.None)
					.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			// A program or a target that does not end is left, so that the caller gets on to end the process.
			await FinishWorkAsync().WaitAsync(FarewellTime, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			// After the exchange, which is what starts it.
			await _authentication.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			await expiry.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			await EndServicesAsync().ConfigureAwait(false);

			EraseWaiting();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_ending.Dispose();
		_exchanged.Dispose();
		_writing.Dispose();
		_asking.Dispose();
	}

	// The authentication has a limit of its own, which starts with the end of the first exchange.
	private async Task ExpireAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _exchanged.Token);

		try
		{
			await Task.Delay(_handshakeTimeout, _time, either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return;
		}

		await DisconnectAsync(SshDisconnectReason.KeyExchangeFailed, "The key exchange took too long.").ConfigureAwait(false);
	}

	/// <summary>Runs one admitted request; <see langword="false"/> when nothing more is read.</summary>
	private async ValueTask<bool> DispatchAsync(SshMonitorMessage request, CancellationToken cancellationToken)
	{
		try
		{
			switch (request)
			{
				case SshMonitorKexInit:
					await OfferAsync(request.Correlation, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorKexStart start:
					return await StartExchangeAsync(start, cancellationToken).ConfigureAwait(false);
				case SshMonitorKexMessage message:
					return await ContinueExchangeAsync(message).ConfigureAwait(false);
				case SshMonitorAuthBegin begin:
					await BeginAuthenticationAsync(begin, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorAuthKeyQuery or SshMonitorAuthPublicKey or SshMonitorAuthHostBased or SshMonitorAuthPassword
					or SshMonitorAuthInteractive or SshMonitorAuthInteractiveAnswer or SshMonitorAuthGss or SshMonitorAuthCustom:
					return await TakeAuthenticationAsync(request).ConfigureAwait(false);
				case SshMonitorHostKeyProof proof:
					return await StartProofAsync(proof, cancellationToken).ConfigureAwait(false);
				case SshMonitorDisconnect left:
					Left = true;
					EndedBy = Enum.IsDefined((SshDisconnectReason)left.Reason) ? (SshDisconnectReason)left.Reason : null;

					return false;
				case SshMonitorSpan span:
					SshServerTelemetry.RecordReported(
						span.Session, span.ValueName, span.ErrorName, span.Reason == 0 ? null : (SshDisconnectReason)span.Reason, span.Duration);
					return true;
				case SshMonitorGlobalReply reply:
					return await TakeGlobalReplyAsync(reply).ConfigureAwait(false);
				case SshMonitorOpenSession open:
					await OpenSessionAsync(open, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorSessionRequest asked:
					return await AskSessionAsync(asked, cancellationToken).ConfigureAwait(false);
				case SshMonitorData data:
					return await DeliverAsync(data).ConfigureAwait(false);
				case SshMonitorCredit credit:
					return await GrantAsync(credit).ConfigureAwait(false);
				case SshMonitorClose close:
					return await CloseStreamAsync(close).ConfigureAwait(false);
				case SshMonitorOpenConnect connect:
					await ConnectAsync(connect, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorListen listen:
					await ListenAsync(listen, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorCancelListen cancel:
					await CancelListenAsync(cancel, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorAuthorize authorize:
					return await AuthorizeAsync(authorize, cancellationToken).ConfigureAwait(false);
				case SshMonitorSftp operation:
					await FilesAsync(operation, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorService service:
					await ServiceAsync(service, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorResumableOpen resumable:
					await OpenResumableAsync(resumable, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorAttach attach:
					await AttachAsync(attach, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorTransportLost:
					_host?.NetworkLost();
					await SendAsync(new SshMonitorDone { Correlation = request.Correlation }, cancellationToken).ConfigureAwait(false);
					return true;
				case SshMonitorReport report:
					await ReportAsync(report, cancellationToken).ConfigureAwait(false);
					return true;
				default:
					await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);
					return true;
			}
		}
		finally
		{
			// What holds a secret was copied by whatever took it.
			request.Erase();
		}
	}

	// What the process says happened is recorded as said by it, never as known. Its names cannot take the place of the
	// monitor's own.
	private async ValueTask ReportAsync(SshMonitorReport report, CancellationToken cancellationToken)
	{
		if (_host is null)
		{
			return;
		}

		Dictionary<string, string> properties = new(StringComparer.Ordinal);

		foreach (SshMonitorField field in report.Fields)
		{
			properties["reported." + field.Name] = field.Value;
		}

		properties["reported"] = "true";

		_ = await _host.Audit.RecordAsync(
			new SshAuditEvent
			{
				Type = report.Event switch
				{
					SshMonitorReportType.KeyExchange => SshAuditEventTypes.KEY_EXCHANGE,
					SshMonitorReportType.Channel => SshAuditEventTypes.CHANNEL,
					SshMonitorReportType.Subsystem => SshAuditEventTypes.SUBSYSTEM,
					SshMonitorReportType.Disconnect => SshAuditEventTypes.DISCONNECT,
					_ => SshAuditEventTypes.CONNECTION,
				},
				Time = default,
				Outcome = report.Failed ? SshAuditOutcome.Failure : SshAuditOutcome.Success,
				Action = report.Event == SshMonitorReportType.EventsLost ? "events-lost" : null,
				Properties = properties,
			},
			cancellationToken).ConfigureAwait(false);
	}

	private ValueTask RefuseAsync(uint correlation, SshMonitorRefusal reason, CancellationToken cancellationToken) =>
		SendAsync(new SshMonitorRefused { Correlation = correlation, Reason = reason }, cancellationToken);

	private void Track(Task work)
	{
		lock (_work)
		{
			_ = _work.RemoveAll(static task => task.IsCompleted);
			_work.Add(work);
		}
	}

	// Work may start more work while it is waited for.
	private async Task FinishWorkAsync()
	{
		while (true)
		{
			Task[] left;

			lock (_work)
			{
				_ = _work.RemoveAll(static task => task.IsCompleted);
				left = [.. _work];
			}

			if (left.Length == 0)
			{
				return;
			}

			await Task.WhenAll(left).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	/// <summary>Tells the process to disconnect the client and reads nothing more.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The connection ends whether or not the process takes the message.")]
	private async ValueTask DisconnectAsync(SshDisconnectReason reason, string description)
	{
		_reason ??= reason;
		// Before the message goes out: a request that crosses it is dropped, not judged.
		_states.Abandon();
		_authority.Close();

		try
		{
			using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(_ending.Token);
			bound.CancelAfter(FarewellTime);
			await SendAsync(
				new SshMonitorDisconnect
				{
					Reason = (uint)reason,
					Description = description.Length > SshMonitorMaximum.TEXT / 4 ? description[..(SshMonitorMaximum.TEXT / 4)] : description,
				},
				bound.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The process is gone or does not read.
		}

		await _ending.CancelAsync().ConfigureAwait(false);
	}

	private ValueTask SendAsync(SshMonitorMessage message, CancellationToken cancellationToken) =>
		SendAsync(message, cancellationToken, cancellationToken);

	// The wait for the turn to write and the write itself may be ended by different things.
	private async ValueTask SendAsync(SshMonitorMessage message, CancellationToken queued, CancellationToken writing)
	{
		ArrayBufferWriter<byte> frame = new();

		try
		{
			SshMonitorCodec.Write(message, frame);
			await _writing.WaitAsync(queued).ConfigureAwait(false);

			try
			{
				// A wait given up can still be handed the turn, when the turn comes before the wait was taken back.
				queued.ThrowIfCancellationRequested();

				// Cancelled only when the connection ends, after which half a message spoils nothing.
				await _channel.WriteAsync(frame.WrittenMemory, writing).ConfigureAwait(false);
				await _channel.FlushAsync(writing).ConfigureAwait(false);
			}
			finally
			{
				_ = _writing.Release();
			}
		}
		finally
		{
			// A frame may hold a secret.
			frame.Clear();
			message.Erase();
		}
	}
}
