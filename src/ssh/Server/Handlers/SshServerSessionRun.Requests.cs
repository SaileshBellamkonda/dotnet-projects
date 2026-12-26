// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

// The requests a session channel takes. Each goes as it came to the authority, which judges and carries it out, and the
// protocol has already refused those that are out of order.
// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9 and 8; RFC 4335 section 3.
internal sealed partial class SshServerSessionRun
{
	private List<ISshChannelRequestHandler> CreateHandlers()
	{
		SshServerSettings settings = _server.Settings;
		List<ISshChannelRequestHandler> handlers = [];

		if (settings.Commands is not null)
		{
			handlers.Add(new Starting(this, Passing(SshSessionRequestNames.EXEC)));
		}

		if (settings.Shell is not null)
		{
			handlers.Add(new Starting(this, Passing(SshSessionRequestNames.SHELL)));
		}

		// What follows means something only to a program, and a consumer's own handler of a request takes its place.
		if (handlers.Count > 0)
		{
			Add(handlers, SshSessionRequestNames.PSEUDO_TERMINAL);
			Add(handlers, SshSessionRequestNames.ENVIRONMENT);
			handlers.AddRange(CreateRunningHandlers());
		}

		// A hosted session takes no subsystem, whose channel could not move to another connection.
		if (_io is not null)
		{
			handlers.Add(new Refusing(SshSessionRequestNames.SUBSYSTEM));
		}
		else if (SshKeyRestrictions.ReplacesSubsystems(_server.User.KeyOptions))
		{
			// The handler stands before every subsystem of the name, so that none runs, also where nothing can run instead.
			handlers.Add(new Starting(this, Passing(SshSessionRequestNames.SUBSYSTEM)));
		}

		return handlers;
	}

	// What acts on a program that runs.
	private List<ISshChannelRequestHandler> CreateRunningHandlers()
	{
		List<ISshChannelRequestHandler> handlers = [];
		Add(handlers, SshSessionRequestNames.WINDOW_CHANGE);
		Add(handlers, SshSessionRequestNames.SIGNAL);
		Add(handlers, SshSessionRequestNames.BREAK);

		return handlers;
	}

	private void Add(List<ISshChannelRequestHandler> handlers, string name)
	{
		if (!_server.Settings.ChannelRequestHandlers.Any(handler => handler.ChannelType == SshChannelTypes.SESSION && handler.RequestName == name))
		{
			handlers.Add(Passing(name));
		}
	}

	private Asked Passing(string requestName) => new(_server, _session, requestName);

	// A request the channel does not take, whatever is registered for it.
	private sealed class Refusing(string requestName) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(false);
	}

	// One request of the session, passed to the authority.
	private sealed class Asked(SshServerConnection server, SshAuthorityProgramId session, string requestName) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			using IDisposable work = server.Work.Enter();

			return await server.Authority.RequestAsync(session, channel, request, cancellationToken).ConfigureAwait(false);
		}
	}

	// A request that starts a program.
	private sealed class Starting(SshServerSessionRun run, Asked asked) : ISshChannelRequestReplyHandler
	{
		public string ChannelType => asked.ChannelType;

		public string RequestName => asked.RequestName;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			using SshServerOperation starting = SshServerTelemetry.StartSession(asked.RequestName);

			try
			{
				bool started = await asked.HandleAsync(channel, request, cancellationToken).ConfigureAwait(false);

				if (started)
				{
					starting.Succeed();
				}

				return started;
			}
			catch (Exception exception)
			{
				starting.Fail(exception);

				throw;
			}
		}

		// The program may end, and the channel close, only now that the reply is on its way.
		public void Replied(ISshChannel channel, SshRequest request, bool succeeded)
		{
			if (succeeded || !request.WantReply)
			{
				run._decided.TrySetResult();
			}
		}
	}
}
