// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class CarrierServer
{
	private const string OWNER = "NetTiller.Protocol.Ssh.Tests";

	private void Configure(ISshServerBuilder builder)
	{
		Gate gate = new(this);
		_ = builder.UsePasswordVerifier(OWNER, gate);
		_ = builder.UsePublicKeyVerifier(OWNER, gate);
		_ = builder.AddAuthorizationPolicy(OWNER, "all", gate);
		_ = builder.ConfigureChannels(channels =>
		{
			channels.AddChannelHandler(OWNER, gate);
			channels.AddChannelHandler(OWNER, new ForwardGate(this));
		});
	}

	private void Record(string method, string userName, bool accepted, bool login)
	{
		_authAttempts.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{method}:{userName}:{accepted}"));
		if (accepted && login)
		{
			_logins.Enqueue(userName);
		}
	}

	/// <summary>Who may log in, what is allowed, and who serves a session channel.</summary>
	private sealed class Gate(CarrierServer server) : ISshPasswordVerifier, ISshPublicKeyVerifier, ISshAuthorizationPolicy, ISshChannelHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default)
		{
			bool accepted = server._options.Accounts.TryGetValue(attempt.UserName, out string? expected) && attempt.Password.Span.SequenceEqual(expected);
			server.Record("password", attempt.UserName, accepted, login: true);
			return ValueTask.FromResult(new SshPasswordVerification { Status = accepted ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected });
		}

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });

		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
		{
			ReadOnlyMemory<byte> offered = attempt.PublicKey.Blob;
			bool accepted = server._options.AuthorizedKeys.TryGetValue(attempt.UserName, out List<byte[]>? keys) && keys.Exists(key => offered.Span.SequenceEqual(key));
			server.Record("publickey", attempt.UserName, accepted, login: !attempt.IsQuery);
			return ValueTask.FromResult(new SshPublicKeyVerification { Accepted = accepted });
		}

		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			Session session = new(server, server.ChannelsOf(request.Connection));
			LibraryChannel channel = await request.AcceptAsync(new GoldBull.Ssh.Channels.SshChannelOptions { RequestHandlers = session.Handlers }, cancellationToken).ConfigureAwait(false);

			// Returning closes the channel and discards what is not read, so wait for both ends to close and for the program.
			await channel.Closed.ConfigureAwait(false);
			await session.Program.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	/// <summary>One session channel: its requests and the program they started.</summary>
	private sealed class Session
	{
		private readonly CarrierServer _server;

		private readonly ChannelCount _channels;

		internal Session(CarrierServer server, ChannelCount channels)
		{
			_server = server;
			_channels = channels;
			Handlers =
			[
				new Request(SshSessionRequestNames.PSEUDO_TERMINAL, OnTerminal),
				new Request(SshSessionRequestNames.SHELL, (channel, _) => OnProgram(channel, "shell", null)),
				new Request(SshSessionRequestNames.EXEC, (channel, request) => OnProgram(channel, "exec", SshSessionRequests.ParseCommand(request))),
				new Request(SshSessionRequestNames.SUBSYSTEM, (channel, _) => OnProgram(channel, "subsystem", null)),
			];
		}

		internal IReadOnlyList<ISshChannelRequestHandler> Handlers { get; }

		internal Task Program { get; private set; } = Task.CompletedTask;

		private bool OnTerminal(LibraryChannel channel, SshRequest request)
		{
			SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(request);
			_server._ptyRequests.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{terminal.Type} {terminal.Size.Columns}x{terminal.Size.Rows}"));
			return true;
		}

		private bool OnProgram(LibraryChannel channel, string kind, string? command)
		{
			_ = Interlocked.Increment(ref _server._channelRequests);
			if (_server._options.MaxChannelsPerConnection is { } limit)
			{
				if (!_channels.TryOpen(limit))
				{
					// The transport does not judge the answer to an exec request, so the device ends the channel as well, the way a
					// device that cannot serve a request does.
					_server._refusedChannels.Enqueue(kind);
					Program = ServerChannel.CloseAfterTheReplyAsync(channel, 1);
					return false;
				}

				WhenClosedByTheClient(channel, _channels.Close);
			}

			if (string.Equals(kind, "shell", StringComparison.Ordinal))
			{
				_ = Interlocked.Increment(ref _server._shells);
				Program = _server.StartShell(channel);
				return true;
			}

			if (command is null)
			{
				return false;
			}

			_server._execRequests.Enqueue(command);
			if (_server._options.RefuseExecAndStaySilent)
			{
				// A channel failure and nothing else. The SSH library of the client does not look at the answer, so the channel looks like a command that is still starting.
				_ = Interlocked.Increment(ref _server._silentExecChannels);
				WhenClosedByTheClient(channel, () => Interlocked.Decrement(ref _server._silentExecChannels));
				Program = ServerChannel.DrainAsync(channel);
				return false;
			}

			Program = _server.StartExec(channel, command);
			return true;
		}

		private sealed class Request(string name, Func<LibraryChannel, SshRequest, bool> handle) : ISshChannelRequestHandler
		{
			public string ChannelType => SshChannelTypes.SESSION;

			public string RequestName => name;

			public ValueTask<bool> HandleAsync(LibraryChannel channel, SshRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult(handle(channel, request));
		}
	}

	/// <summary>The channels one connection carries now, for <see cref="CarrierServerOptions.MaxChannelsPerConnection"/>.</summary>
	private sealed class ChannelCount
	{
		private readonly Lock _gate = new();

		private int _open;

		internal bool TryOpen(int limit)
		{
			lock (_gate)
			{
				if (_open >= limit)
				{
					return false;
				}

				_open++;
				return true;
			}
		}

		internal void Close()
		{
			lock (_gate)
			{
				if (_open > 0)
				{
					_open--;
				}
			}
		}
	}
}
