// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// What a handler or a subsystem that runs in the network process may do. The monitor puts the same wrapper around a
// stand-in as one process puts around the handler, so the rules, the restrictions of the key and the audit are the same.
// Only registered names are judged, with the user, the connection and the target the monitor finds itself.
// Specification: RFC 4254 sections 4, 5.1, 5.4 and 6.5.
internal sealed partial class SshMonitorDispatcher
{
	private volatile bool _sessionHandlerAllowed;

	private async ValueTask<bool> AuthorizeAsync(SshMonitorAuthorize request, CancellationToken cancellationToken)
	{
		if (_host is not { } host)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);

			return true;
		}

		SshMonitorChannel? session = null;

		if (request.SessionId != 0)
		{
			Held? held = FindStream(request.SessionId, out bool issued);

			if (held is null && !issued)
			{
				return await GoneAsync(issued, request.Type).ConfigureAwait(false);
			}

			if (held is null || (held.Program is null && held.Handlers is null))
			{
				await RefuseAsync(request.Correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

				return true;
			}

			session = held.Channel;
		}

		_ = await AnswerBesideAsync(
			request.Correlation,
			async () =>
			{
				// What makes an endpoint for a session is judged as the forwarding it asks for.
				if (session is not null && request.Kind == SshMonitorAuthorizeKind.ChannelRequest && request.ChannelType == SshChannelTypes.SESSION
					&& host.Settings.RunsAsAccount
					&& host.Settings.AccountForwardings.FirstOrDefault(item => item.RequestName == request.RequestName) is { } forwarding)
				{
					return await ForwardRequestAsync(host, session, forwarding, request, cancellationToken).ConfigureAwait(false);
				}

				if (!await IsAllowedAsync(host, request, session, cancellationToken).ConfigureAwait(false))
				{
					return (Refused(SshMonitorRefusal.Denied), null);
				}

				// What was allowed runs in the network process, where the monitor sees none of its traffic.
				_runsUnseen |= request.Kind != SshMonitorAuthorizeKind.GlobalRequest;

				return ((SshMonitorMessage)new SshMonitorDone(), (Action?)null);
			},
			cancellationToken).ConfigureAwait(false);

		return true;
	}

	private async Task<(SshMonitorMessage Reply, Action? Sent)> ForwardRequestAsync(
		SshServerConnection host,
		SshMonitorChannel session,
		ISshAccountForwarding forwarding,
		SshMonitorAuthorize request,
		CancellationToken cancellationToken = default)
	{
		if (!host.Settings.ChannelRequestHandlers.Any(
			handler => handler.ChannelType == request.ChannelType && handler.RequestName == request.RequestName))
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		// A drain or a termination waits for it, as for every request that is judged.
		using IDisposable work = host.Work.Enter();
		SshAuthorizationRequest asked = SshAuthorizationTarget.Request(
			host.User, session, new SshRequest(request.RequestName, request.Data, WantReply: true));

		// As in one process: where middleware may refuse the forwarding, the allowance of its request waits for them.
		SshPendingAllowance allowance = new(token => SshServerRequestPipeline.RecordAllowedAsync(host, asked, token));

		if (!await SshServerRequestPipeline.JudgesAsync(host, asked, host.Approvals.While(session.Closed), cancellationToken).ConfigureAwait(false)
			|| (!SshServerRequestPipeline.Observes<SshForwardingMiddlewareContext>(host)
				&& !await allowance.RecordAsync(cancellationToken).ConfigureAwait(false)))
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		(SshMonitorMessage Reply, Action? Sent) answer = await ForwardSessionAsync(
			host,
			session,
			forwarding,
			request.Data,
			new SshForwardingAsk(SshAuthorizationKind.ChannelRequest, request.RequestName, allowance),
			cancellationToken).ConfigureAwait(false);

		// What did not come as far as the slot was allowed all the same.
		_ = await allowance.RecordAsync(cancellationToken).ConfigureAwait(false);

		return answer;
	}

	private async ValueTask<bool> IsAllowedAsync(
		SshServerConnection host,
		SshMonitorAuthorize asked,
		SshMonitorChannel? session,
		CancellationToken cancellationToken)
	{
		StandIn standIn = new(asked.ChannelType, asked.RequestName);

		switch (asked.Kind)
		{
			case SshMonitorAuthorizeKind.ChannelOpen:
				ISshChannelHandler? opening = host.Settings.ChannelHandlers.FirstOrDefault(handler => handler.ChannelType == asked.ChannelType);

				if (opening is null)
				{
					return false;
				}

				// A session under a name of its own is judged as a session.
				ISshChannelHandler inner = opening is ISshServerSessionChannelHandler ? new SessionStandIn(asked.ChannelType) : standIn;
				OpenStandIn open = new(_connection, asked.ChannelType, asked.Data, Detached(asked.ChannelType, closed: true));
				await new SshAuthorizedChannelHandler(host, inner).HandleAsync(open, cancellationToken).ConfigureAwait(false);

				// A handler of its own for "session" takes the place of the server's session, so there is none to open.
				_sessionHandlerAllowed |= open.Accepted && asked.ChannelType == SshChannelTypes.SESSION;

				return open.Accepted;
			case SshMonitorAuthorizeKind.ChannelRequest:
				// A session is named, and nothing else takes the name of one.
				if ((session is null) == (asked.ChannelType == SshChannelTypes.SESSION)
					|| !host.Settings.ChannelRequestHandlers.Any(
						handler => handler.ChannelType == asked.ChannelType && handler.RequestName == asked.RequestName))
				{
					return false;
				}

				return await new SshAuthorizedRequestHandler(host, standIn)
					.HandleAsync(session ?? Detached(asked.ChannelType, closed: false), new SshRequest(asked.RequestName, asked.Data, WantReply: true), cancellationToken)
					.ConfigureAwait(false);
			case SshMonitorAuthorizeKind.GlobalRequest:
				if (!host.Settings.GlobalRequestHandlers.Any(handler => handler.RequestName == asked.RequestName))
				{
					return false;
				}

				SshRequestReply reply = await new SshAuthorizedGlobalRequestHandler(host, standIn)
					.HandleAsync(_connection, new SshRequest(asked.RequestName, asked.Data, WantReply: true), cancellationToken)
					.ConfigureAwait(false);

				return reply.Succeeded;
			case SshMonitorAuthorizeKind.Subsystem:
				string name = SshSessionRequests.ParseSubsystem(new SshRequest(SshSessionRequestNames.SUBSYSTEM, asked.Data, WantReply: true));

				// A subsystem runs on a session, whose opening is where its policy and a drain are applied.
				if (!(_sessionHandlerAllowed || HasOpenSession())
					|| !host.Settings.Subsystems.Any(subsystem => subsystem.Name == name))
				{
					return false;
				}

				SubsystemStandIn started = new(name, _connection, Detached(SshChannelTypes.SESSION, closed: true));
				await new SshAuthorizedSubsystem(host, started).RunAsync(started, cancellationToken).ConfigureAwait(false);

				// Only now may the connection send requests of the subsystem.
				if (started.Ran)
				{
					_ = _servicesAllowed.Add(name);
				}

				return started.Ran;
			default:
				return false;
		}
	}

	// A channel for the rules to look at, which is in no table and carries nothing. One that is closed is what is taken
	// off the list at once; one a request waits on an approval for is not.
	private SshMonitorChannel Detached(string channelType, bool closed)
	{
		SshMonitorChannel channel = new(0, channelType, _connection, static _ => ValueTask.CompletedTask);

		if (closed)
		{
			channel.CloseByPeer();
		}

		return channel;
	}

	private sealed class StandIn(string channelType, string requestName) : ISshChannelHandler, ISshChannelRequestHandler, ISshGlobalRequestHandler
	{
		public string ChannelType => channelType;

		public string RequestName => requestName;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			_ = await request.AcceptAsync(options: null, cancellationToken).ConfigureAwait(false);

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}

	// It hosts no session, so a key that limits sessions refuses a handler of a session of its own here, also one that would
	// host the server's session and be let through in one process: whether it does is the word of the network process, and
	// no session can be hosted across the two.
	private sealed class SessionStandIn(string channelType) : ISshServerSessionChannelHandler
	{
		public string ChannelType => channelType;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			_ = await request.AcceptAsync(options: null, cancellationToken).ConfigureAwait(false);
	}

	private sealed class OpenStandIn(ISshConnection connection, string channelType, ReadOnlyMemory<byte> data, ISshChannel channel) : ISshChannelOpenRequest
	{
		public bool Accepted { get; private set; }

		public ISshConnection Connection => connection;

		public string ChannelType => channelType;

		public ReadOnlyMemory<byte> Data => data;

		public ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
		{
			Accepted = true;

			return ValueTask.FromResult(channel);
		}
	}

	private sealed class SubsystemStandIn(string name, ISshConnection connection, ISshChannel channel) : ISshSubsystem, ISshSubsystemRequest
	{
		public bool Ran { get; private set; }

		public string Name => name;

		public ISshConnection Connection => connection;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Ran = true;
			_ = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}

		public ValueTask<ISshChannel> AcceptAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(channel);
	}
}
