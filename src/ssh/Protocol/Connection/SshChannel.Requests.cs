// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Registry;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// The requests of both directions. Those of the peer are served one at a time for each channel, so that the replies keep
// their order, and the rules of a session are applied as each is taken.
// Specification: RFC 4254 sections 5.4 and 6; RFC 4335 section 3.
internal sealed partial class SshChannel
{
	private readonly Queue<TaskCompletionSource<bool>> _requests = new();
	private readonly Queue<PeerRequest> _peerRequests = new();

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Handlers may still hold its token; it has no timer and no wait handle to release.")]
	private readonly CancellationTokenSource _cancellation = new();

	// Completes with the token, for a wait that code which ignores the token cannot hold up.
	private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private bool _serving;
	private bool _started;

	// Set on a channel that takes over a program: nothing but what acts on it is taken.
	private bool _onlyActs;
	private bool _hasTerminal;
	private bool _exitReported;
	private int _environmentVariables;
	private int _unanswered;
	private int _exitsWaiting;

	/// <summary>Says that a program already runs, before the channel is confirmed.</summary>
	public void ProgramRuns()
	{
		_started = true;
		_onlyActs = true;
	}

	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		if (!SshNames.IsValid(request.Name))
		{
			throw new ArgumentException("The request name is not a valid name.", nameof(request));
		}

		_connection.CheckDataSize(request.Data.Length, nameof(request));
		cancellationToken.ThrowIfCancellationRequested();
		// Gap CON-G7.
		TaskCompletionSource<bool>? reply = request.WantReply ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
		Task<bool> answered;

		lock (_gate)
		{
			ThrowIfCannotSend();
			_connection.Active(this);
			byte[] body = SshConnectionMessages.ChannelRequest(_peerNumber, request);

			if (reply is null)
			{
				answered = SucceedAsync(_connection.Send(SshMessageNumbers.CHANNEL_REQUEST, body));
			}
			else
			{
				_requests.Enqueue(reply);
				_connection.Post(SshMessageNumbers.CHANNEL_REQUEST, body);
				_connection.Wake();
				answered = reply.Task;
			}
		}

		return await answered.WaitAsync(cancellationToken).ConfigureAwait(false);

		static async Task<bool> SucceedAsync(Task sent)
		{
			await sent.ConfigureAwait(false);

			return true;
		}
	}

	/// <summary>Gets a value indicating whether a request of this side has yet to be answered.</summary>
	public bool AwaitsReply => _requests.Count > 0;

	/// <summary>Matches a reply with the oldest request that waits for one.</summary>
	public void ReceiveReply(bool succeeded)
	{
		if (!_requests.TryDequeue(out TaskCompletionSource<bool>? reply))
		{
			throw SshTransport.Violation("A channel reply came with no request outstanding.");
		}

		reply.TrySetResult(succeeded);
	}

	/// <summary>Takes a request of the peer. It never waits: a handler runs on its own task.</summary>
	public void ReceiveRequest(ref SshDataReader reader, ReadOnlySpan<byte> body)
	{
		ReadOnlySpan<byte> type = reader.ReadString();
		bool wantReply = reader.ReadBoolean();

		// RFC 4254 section 5.3: nothing follows this side's close.
		// Gap CON-G15.
		if (_closeSent)
		{
			return;
		}

		string name = SshConnection.NameOf(type);

		// Nothing is owed before it and nothing can handle it, so it is answered at once.
		bool handled = _connection.CanHandle(ChannelType, name, _handlers);

		if (!_serving && !handled)
		{
			if (wantReply)
			{
				_connection.Reply(SshMessageNumbers.CHANNEL_FAILURE, SshConnectionMessages.Channel(_peerNumber));
			}

			return;
		}

		if (_unanswered >= _connection.MaximumPendingChannelRequests)
		{
			throw SshConnection.Exceeded(nameof(SshLimits.MaximumPendingChannelRequests));
		}

		if (handled)
		{
			_connection.Active(this);
		}

		byte[] data = body[^reader.Remaining..].ToArray();
		_connection.HoldRequest(data.Length);
		PeerRequest request = new(name, data, wantReply);
		_exitsWaiting += request.IsExit ? 1 : 0;
		_unanswered++;
		_peerRequests.Enqueue(request);

		if (!_serving)
		{
			_serving = true;
			_connection.TaskStarted();
			_ = Task.Run(ServeRequestsAsync);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A plug-in's failure is answered with failure and the next request is served.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "The request is answered with failure, which is all there is to do.")]
	private async Task ServeRequestsAsync()
	{
		while (true)
		{
			PeerRequest request;

			lock (_gate)
			{
				if (!_peerRequests.TryDequeue(out request))
				{
					_serving = false;
					_connection.TaskEnded();

					return;
				}

				_connection.ReleaseRequest(request.Data.Length);
			}

			// Null when the request was already answered.
			bool? succeeded = false;
			ISshChannelRequestReplyHandler? told = null;

			try
			{
				(succeeded, told) = await ServeAsync(request).ConfigureAwait(false);
			}
			catch (Exception)
			{
				// Only plug-in code brings this about, such as a property that throws.
			}

			lock (_gate)
			{
				// One whose handler is still to be told stays counted until it has been.
				if (told is null)
				{
					_unanswered--;
				}
				else
				{
					_connection.TaskStarted();
				}

				if (succeeded == true)
				{
					Note(request.Name);
				}

				if (succeeded is bool result && request.WantReply && !_closeSent && _end is null)
				{
					byte number = result ? SshMessageNumbers.CHANNEL_SUCCESS : SshMessageNumbers.CHANNEL_FAILURE;
					_connection.Reply(number, SshConnectionMessages.Channel(_peerNumber));
				}

				if (request.IsExit && --_exitsWaiting == 0 && (_peerClosed || _end is not null))
				{
					_closed.TrySetResult();
				}
			}

			// Outside the lock and on a task of its own, so that it holds up nothing; the reply is queued by now.
			if (told is not null)
			{
				bool result = succeeded == true;
				_ = Task.Run(() => Tell(told, request, result));
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler's failure is logged and never ends the connection.")]
	private void Tell(ISshChannelRequestReplyHandler handler, PeerRequest request, bool succeeded)
	{
		try
		{
			handler.Replied(this, request.ToRequest(), succeeded);
		}
		catch (Exception exception)
		{
			_connection.ReplyHandlerFailed(exception);
		}
		finally
		{
			lock (_gate)
			{
				_unanswered--;
				_connection.TaskEnded();
			}
		}
	}

	private async Task<(bool? Succeeded, ISshChannelRequestReplyHandler? Told)> ServeAsync(PeerRequest request)
	{
		ISshChannelRequestHandler? handler = null;
		ISshSubsystem? subsystem = null;

		lock (_gate)
		{
			// Nobody waits for an answer on a closed channel. A request that wants none was sent to be carried out before
			// the close, and how a program ended is wanted even when the connection is gone.
			bool dropped = request.WantReply ? _closeSent || _end is not null : _end is not null && !request.IsExit;

			if (!dropped && IsAllowed(request))
			{
				(handler, subsystem) = Choose(request);
			}
		}

		if (subsystem is not null)
		{
			return (await StartSubsystemAsync(subsystem, request.WantReply).ConfigureAwait(false), null);
		}

		return handler is null
			? (false, null)
			: (await CallAsync(handler, request).ConfigureAwait(false), handler as ISshChannelRequestReplyHandler);
	}

	// The rules of a session, which hold whoever handles the request. The caller holds the lock.
	private bool IsAllowed(PeerRequest request)
	{
		string name = request.Name;

		if (name.Length == 0 || ChannelType != SshChannelTypes.SESSION)
		{
			return name.Length > 0;
		}

		if (_onlyActs && name is not (SshSessionRequestNames.WINDOW_CHANGE or SshSessionRequestNames.SIGNAL or SshSessionRequestNames.BREAK) && !request.IsExit)
		{
			return false;
		}

		bool starts = name is SshSessionRequestNames.SHELL or SshSessionRequestNames.EXEC or SshSessionRequestNames.SUBSYSTEM;
		bool prepares = name is SshSessionRequestNames.PSEUDO_TERMINAL or SshSessionRequestNames.ENVIRONMENT;

		// RFC 4254 sections 6.2 and 6.5: a client starts nothing for a server.
		if (!_connection.IsServer && (starts || prepares))
		{
			return false;
		}

		// One program for a channel, and what prepares it comes before it.
		// Gaps CON-G8, CON-G10.
		if (_started && (starts || prepares))
		{
			return false;
		}

		// Gap CON-G9.
		if (request.IsExit)
		{
			// The first report of how the program ended is kept.
			bool first = !_exitReported;
			_exitReported = true;

			return first;
		}

		return name switch
		{
			// Gap CON-G13.
			// RFC 4335 section 3: before any program or terminal there is nothing to break.
			SshSessionRequestNames.BREAK => _started || _hasTerminal,
			SshSessionRequestNames.SIGNAL => Reads(request, static signal => SshSessionRequests.IsSignalName(SshSessionRequests.ParseSignal(signal))),

			// A null byte would cut the text short for whoever hands it to the system.
			SshSessionRequestNames.EXEC => Reads(request, static command => !SshSessionRequests.ParseCommand(command).Contains('\0', StringComparison.Ordinal)),
			SshSessionRequestNames.ENVIRONMENT => HasRoomForVariable() && Reads(request, IsVariable),
			_ => true,
		};

		static bool IsVariable(SshRequest request)
		{
			(string variable, string value) = SshSessionRequests.ParseEnvironmentVariable(request);

			return variable.Length > 0 && variable.AsSpan().IndexOfAny('=', '\0') < 0 && !value.Contains('\0', StringComparison.Ordinal);
		}
	}

	private bool HasRoomForVariable()
	{
		bool room = _environmentVariables < _connection.MaximumEnvironmentVariables;

		if (!room)
		{
			_connection.Refused(nameof(SshLimits.MaximumChannelEnvironmentVariables));
		}

		return room;
	}

	private static bool Reads(PeerRequest request, Func<SshRequest, bool> check)
	{
		try
		{
			return check(request.ToRequest());
		}
		catch (SshException)
		{
			return false;
		}
	}

	// The handlers of this channel come first, then the subsystem of the name, then the registered handlers.
	private (ISshChannelRequestHandler? Handler, ISshSubsystem? Subsystem) Choose(PeerRequest request)
	{
		ISshChannelRequestHandler? handler = _handlers.FirstOrDefault(
			candidate => candidate.RequestName == request.Name && candidate.ChannelType == ChannelType);

		if (handler is not null)
		{
			return (handler, null);
		}

		if (request.Name == SshSessionRequestNames.SUBSYSTEM && ChannelType == SshChannelTypes.SESSION)
		{
			ISshSubsystem? subsystem = null;
			Reads(request, start => (subsystem = _connection.FindSubsystem(SshSessionRequests.ParseSubsystem(start))) is not null);

			if (subsystem is not null)
			{
				return (null, subsystem);
			}
		}

		return (_connection.FindHandler(ChannelType, request.Name), null);
	}

	// What a request that succeeded changes. The caller holds the lock.
	private void Note(string name)
	{
		switch (name)
		{
			case SshSessionRequestNames.SHELL or SshSessionRequestNames.EXEC or SshSessionRequestNames.SUBSYSTEM:
				_started = true;
				break;
			case SshSessionRequestNames.PSEUDO_TERMINAL:
				_hasTerminal = true;
				break;
			case SshSessionRequestNames.ENVIRONMENT:
				_environmentVariables++;
				break;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler's failure is answered with failure and never ends the connection.")]
	private async Task<bool> CallAsync(ISshChannelRequestHandler handler, PeerRequest request)
	{
		// One that wants no reply outlives the close of its channel.
		CancellationToken token = request.WantReply ? _cancellation.Token : _connection.Closing;

		try
		{
			return await handler.HandleAsync(this, request.ToRequest(), token).ConfigureAwait(false);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private void FailRequests(SshException error)
	{
		while (_requests.TryDequeue(out TaskCompletionSource<bool>? reply))
		{
			reply.TrySetException(error);
		}
	}

	private readonly record struct PeerRequest(string Name, byte[] Data, bool WantReply)
	{
		public bool IsExit => Name is SshSessionRequestNames.EXIT_STATUS or SshSessionRequestNames.EXIT_SIGNAL;

		public SshRequest ToRequest() => new(Name, Data, WantReply);
	}
}
