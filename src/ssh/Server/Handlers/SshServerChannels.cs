// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The channel types one server connection takes: those of the consumer, and sessions unless a consumer handles them.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.1 and 6.1.</remarks>
internal static class SshServerChannels
{
	public static IReadOnlyList<ISshChannelHandler> Create(SshServerConnection server)
	{
		List<ISshChannelHandler> handlers = [.. server.Settings.ChannelHandlers];

		if (!handlers.Exists(static handler => handler.ChannelType == SshChannelTypes.SESSION))
		{
			handlers.Add(new SshServerSessionChannel(server));
		}

		return [.. handlers.Select(handler => new SshAuthorizedChannelHandler(server, handler))];
	}
}

/// <summary>
/// A session channel: it waits for the request that starts a program, then runs that program to its end. The program's
/// end is told to the client and the channel closed; a channel that closes first ends the program.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.3, 6.5 and 6.10.</remarks>
internal sealed class SshServerSessionChannel(SshServerConnection server) : ISshChannelHandler
{
	public string ChannelType => SshChannelTypes.SESSION;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		Session session = new(server);
		ISshChannel channel = await request
			.AcceptAsync(new SshChannelOptions { RequestHandlers = session.Handlers }, cancellationToken)
			.ConfigureAwait(false);
		await session.RunAsync(channel, cancellationToken).ConfigureAwait(false);
	}

	private sealed class Session
	{
		private readonly Lock _gate = new();
		private readonly TaskCompletionSource _replied = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly SshServerConnection _server;
		private ISshSessionProgram? _program;
		private bool _over;

		public Session(SshServerConnection server)
		{
			_server = server;
			List<ISshChannelRequestHandler> handlers = [];

			if (server.Settings.Commands is { } commands)
			{
				handlers.Add(new Start(this, SshSessionRequestNames.EXEC, async (session, request, token) =>
					await commands.StartAsync(session, SshSessionRequests.ParseCommand(request), token).ConfigureAwait(false)));
			}

			if (server.Settings.Shell is { } shell)
			{
				handlers.Add(new Start(this, SshSessionRequestNames.SHELL, async (session, _, token) =>
					await shell.StartAsync(session, token).ConfigureAwait(false)));
			}

			Handlers = handlers;
		}

		public IReadOnlyList<ISshChannelRequestHandler> Handlers { get; }

		public async Task RunAsync(ISshChannel channel, CancellationToken cancellationToken)
		{
			_ = await Task.WhenAny(_replied.Task, channel.Closed).ConfigureAwait(false);
			ISshSessionProgram? program;

			lock (_gate)
			{
				_over = true;
				program = _program;
			}

			if (program is null)
			{
				return;
			}

			try
			{
				await ReportEndAsync(channel, program, cancellationToken).ConfigureAwait(false);
				await channel.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				await EndAsync(program).ConfigureAwait(false);
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program's failure closes its channel only.")]
		private async Task ReportEndAsync(ISshChannel channel, ISshSessionProgram program, CancellationToken cancellationToken)
		{
			try
			{
				Task<SshSessionExit> completion = program.Completion;

				if (await Task.WhenAny(completion, channel.Closed).ConfigureAwait(false) != completion)
				{
					return;
				}

				SshRequest exit = SshSessionRequests.Exit(await completion.ConfigureAwait(false));
				_ = await channel.SendRequestAsync(exit, cancellationToken).ConfigureAwait(false);
				await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (channel.Closed.IsCompleted || cancellationToken.IsCancellationRequested
				|| exception is ObjectDisposedException or SshException)
			{
				// The channel went first; there is nobody left to tell.
			}
			catch (Exception exception)
			{
				SshServerLog.ProgramFailed(_server.Settings.Logger, exception);
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program that fails to stop is logged and left.")]
		private async Task EndAsync(ISshSessionProgram program)
		{
			try
			{
				await program.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				SshServerLog.ProgramFailed(_server.Settings.Logger, exception);
			}
		}

		// One request that starts a program: authorization first, then the consumer's handler.
		private sealed class Start(
			Session owner,
			string requestName,
			Func<ISshServerSession, SshRequest, CancellationToken, ValueTask<ISshSessionProgram>> start) : ISshChannelRequestReplyHandler
		{
			public string ChannelType => SshChannelTypes.SESSION;

			public string RequestName => requestName;

			public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
			{
				using IDisposable work = owner._server.Work.Enter();

				SshAuthorizationRequest asked = new()
				{
					Kind = SshAuthorizationKind.ChannelRequest,
					User = owner._server.User,
					Connection = channel.Connection,
					ChannelType = channel.ChannelType,
					RequestName = requestName,
					Target = SshAuthorizationTarget.Of(channel.ChannelType, request),
					Data = request.Data,
				};

				if (!await owner._server.Settings.Authorization.AllowsAsync(asked, cancellationToken).ConfigureAwait(false))
				{
					return false;
				}

				ISshSessionProgram program = await start(new ServerSession(owner._server.User, channel), request, cancellationToken)
					.ConfigureAwait(false);
				bool kept;

				lock (owner._gate)
				{
					kept = !owner._over;

					if (kept)
					{
						owner._program = program;
					}
				}

				if (!kept)
				{
					// The channel closed while the program started.
					await owner.EndAsync(program).ConfigureAwait(false);
				}

				return kept;
			}

			// The program may end, and the channel close, only now that the success is on its way.
			public void Replied(ISshChannel channel, SshRequest request, bool succeeded)
			{
				if (succeeded)
				{
					owner._replied.TrySetResult();
				}
			}
		}
	}

	private sealed class ServerSession(SshAuthenticatedUser user, ISshChannel channel) : ISshServerSession
	{
		public SshAuthenticatedUser User => user;

		public ISshChannel Channel => channel;

		public SshTerminalRequest? Terminal => null;

		public IReadOnlyDictionary<string, string> Environment => FrozenDictionary<string, string>.Empty;
	}
}
