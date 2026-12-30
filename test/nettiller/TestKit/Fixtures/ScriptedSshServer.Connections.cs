// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

using FxSsh;
using FxSsh.Algorithms;
using FxSsh.Services;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	private SshServer CreateServer(int port)
	{
		SshServer server = new(new StartingInfo(IPAddress.Loopback, port, SERVER_BANNER));
		server.AddHostKey(HOST_KEY_ALGORITHM, _hostKeyPem.Value);
		server.ExceptionRaised += (_, exception) => OnServerException(exception);
		server.ConnectionAccepted += OnConnectionAccepted;
		return server;
	}

	private void OnServerException(Exception exception)
	{
		if (IsClientLeaving(exception))
		{
			_ = Interlocked.Increment(ref _lostConnections);
			return;
		}

		_errors.Enqueue("FxSsh: " + SocketFailureText(exception));
	}

	/// <summary>Tells whether an exception that FxSsh raised is a client that closed its TCP stream (the reason <see cref="DisconnectReason.ConnectionLost"/>), which is not a fault of the server.</summary>
	/// <param name="exception">The exception that FxSsh raised.</param>
	/// <returns><see langword="true"/> for the loss of the connection by the client; <see langword="false"/> for every other exception.</returns>
	internal static bool IsClientLeaving(Exception exception) => exception is SshConnectionException { DisconnectReason: DisconnectReason.ConnectionLost };

	private void OnConnectionAccepted(object? sender, Session session)
	{
		int position = Interlocked.Increment(ref _acceptedSessions);
		_ = Interlocked.Increment(ref _activeSessions);
		_ = _sessions.TryAdd(session, 0);
		_received?.Connected(position);
		TaskCompletionSource sessionEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
		session.Disconnected += (_, _) =>
		{
			_ = _sessions.TryRemove(session, out _);
			_ = Interlocked.Decrement(ref _activeSessions);
			_ = sessionEnded.TrySetResult();
		};

		ChannelCount channels = new();
		ScriptedFault? fault = _options.Fault is { } candidate && candidate.AppliesTo(position) ? candidate : null;
		if (fault is { Stage: ScriptedFaultStage.KeyExchange })
		{
			session.KeysExchanged += (_, _) => TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
		}

		session.ServiceRegistered += (_, service) =>
		{
			if (service is UserAuthService auth)
			{
				auth.UserAuth += OnUserAuth;
			}
			else if (service is ConnectionService connection)
			{
				ChannelDataTap tap = ChannelDataTap.Install(connection, message => _errors.Enqueue(message));
				connection.PtyReceived += (_, pty) =>
				{
					string request = string.Create(CultureInfo.InvariantCulture, $"{pty.Terminal} {pty.WidthChars}x{pty.HeightRows}");
					_ptyRequests.Enqueue(request);
					_received?.Request(position, pty.Channel, "pty " + request);
				};
				connection.CommandOpened += (_, args) => OnCommandOpened(session, position, fault, tap, sessionEnded.Task, channels, args);
				if (fault is { Stage: ScriptedFaultStage.Login })
				{
					_ = TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
				}
			}
		};
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The disconnect is best effort: the client may already be gone, and FxSsh raises whatever a closed socket raises. A failed injection shows in a test as a fault that never happened (Faults), never as an exception inside FxSsh's message loop.")]
	private bool TryDisconnect(Session session, DisconnectReason reason, string description, string what)
	{
		try
		{
			_faults.Enqueue(what);
			session.Disconnect(reason, description);
			return true;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
			return false;
		}
	}

	private void OnUserAuth(object? sender, UserAuthArgs args)
	{
		string? account = args.Username;
		if (_options.AcceptsLoginOptions && account is not null && account.IndexOf('+', StringComparison.Ordinal) is > 0 and int plus)
		{
			account = account[..plus];
		}

		bool accepted = string.Equals(args.AuthMethod, "password", StringComparison.Ordinal)
			&& account is not null
			&& _options.Accounts.TryGetValue(account, out string? password)
			&& string.Equals(password, args.Password, StringComparison.Ordinal);
		args.Result = accepted;
		if (accepted)
		{
			_logins.Enqueue(account!);
			_loginNames.Enqueue(args.Username!);
		}
	}

	private void OnCommandOpened(Session session, int position, ScriptedFault? fault, ChannelDataTap tap, Task sessionEnded, ChannelCount channels, CommandRequestedArgs args)
	{
		// Passive: every request is recorded, a refused one (SCP) included, and the bytes of the channel are recorded beside the pump, which is not touched. The bytes are taken from the
		// tap, which sees them when the session reads them from the socket; the DataReceived event of FxSsh would lose the last line of a client that disconnects right after it.
		if (_received is { } received)
		{
			received.Request(position, args.Channel, args.CommandText is null ? args.ShellType : args.ShellType + " " + args.CommandText);
			tap.Subscribe(args.Channel.ServerChannelId, data => received.Data(position, args.Channel, data.Span));
		}

		// A device that accepts a number of channels per connection refuses the request of a further one, whatever it asks for.
		if (_options.MaxChannelsPerConnection is { } limit)
		{
			if (!channels.TryOpen(limit))
			{
				_refusedChannels.Enqueue($"{args.ShellType} on connection {position}");
				args.Agreed = false;

				// FxSsh answers the request with a failure once this handler returns. The transport does not judge the answer to an exec request, so the device ends the channel as well, the way a
				// device that cannot serve a request does; the client then sees a channel that ended before anything was said.
				CloseAfterTheReply(args.Channel);
				return;
			}

			args.Channel.CloseReceived += (_, _) => channels.Close();
		}

		// Only an interactive shell is served: SCP (an exec request) is refused, unless a fault plays an SCP server that fails.
		if (!string.Equals(args.ShellType, "shell", StringComparison.Ordinal))
		{
			args.Agreed = false;
			if (fault is { Stage: ScriptedFaultStage.ScpErrorLine })
			{
				args.Agreed = true;
				_faults.Enqueue($"{fault.Stage} on connection {position}");

				// The protocol: a status byte (1 is a warning, 2 is fatal) and a line of text. The client reads it as the answer to whichever step it is in.
				args.Channel.SendData(Encoding.UTF8.GetBytes("\u0002" + fault.Text + "\n"));
				CloseAfterTheReply(args.Channel);
			}
			else if (fault is { Stage: ScriptedFaultStage.ScpDisconnect })
			{
				_ = TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
			}

			return;
		}

		args.Agreed = true;
		Func<ManualTimeProvider, IDeviceTransport> attach = _transportFactory ?? AttachDevice();
		Func<string, bool> faultOnLine = line =>
			fault is { Stage: ScriptedFaultStage.ShellLine } && (fault.LinePrefix is null || line.StartsWith(fault.LinePrefix, StringComparison.Ordinal))
			&& TryDisconnect(session, fault.Reason, fault.Text, $"{fault.Stage} on connection {position}");
		Shell shell = new(args.Channel, tap, sessionEnded, attach, _options, _errors.Enqueue, _stalledLines.Enqueue, _mismatches.Enqueue, faultOnLine, _shutdown.Token);
		_pumps.Enqueue(shell.Start());
		ShellOpened?.Invoke(args.Channel, tap);
	}

	// FxSsh answers a request when its handler returns, and a channel that was closed cannot be answered any more (RFC 4254 section 5.3): the client would end the connection. So a channel that the
	// handler of a request ends is closed a moment after it returned.
	private static void CloseAfterTheReply(SessionChannel channel) =>
		_ = Task.Delay(TimeSpan.FromMilliseconds(50)).ContinueWith(
			finished =>
			{
				try
				{
					channel.SendEof();
					channel.SendClose(1);
				}
				catch (Exception ex) when (ex is ObjectDisposedException or IOException or InvalidOperationException or SocketException or SshConnectionException)
				{
					// The client is gone: nothing to tell it.
					_ = ex;
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);

	// Makes the simulated device of a new shell and remembers it, before the shell starts, so that a test that reads Devices as soon as the shell opened finds it.
	private Func<ManualTimeProvider, IDeviceTransport> AttachDevice()
	{
		ScriptedDevice device = _deviceFactory!();
		_devices.Enqueue(device);
		return device.Attach;
	}
}
