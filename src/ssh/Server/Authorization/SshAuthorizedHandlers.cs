// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>A channel handler behind authorization, whose channels the connection lists.</summary>
/// <remarks>Specification: RFC 4254 section 5.1.</remarks>
internal sealed class SshAuthorizedChannelHandler(SshServerConnection server, ISshChannelHandler inner) : ISshChannelHandler
{
	public string ChannelType => inner.ChannelType;

	public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
	{
		using IDisposable work = server.Work.Enter();
		using SshServerOperation opening = SshServerTelemetry.StartChannel(request.ChannelType);

		// A session under a name of its own is a session to every rule; the policies are asked when it is accepted, so
		// that its handler refuses first what nobody is to be asked about.
		bool session = inner is ISshServerSessionChannelHandler;

		if (SshServerRequestPipeline.Drains(server, request.ChannelType, session))
		{
			throw Refused();
		}

		// What a handler of a consumer does with a session is out of sight, so no attribute could be applied there.
		SshAuthorizationRequest asked = new()
		{
			Kind = SshAuthorizationKind.ChannelOpen,
			User = server.User,
			Connection = request.Connection,
			ChannelType = request.ChannelType,
			Data = request.Data,
		};

		if (request.ChannelType == SshChannelTypes.SESSION && inner is not SshServerSessionChannel
			&& SshKeyRestrictions.LimitsSessions(server.User.KeyOptions))
		{
			_ = await server.Audit.DeniedAsync(asked, cancellationToken).ConfigureAwait(false);

			throw Refused();
		}

		try
		{
			SshAnsweredRun run = new();
			ISshChannelOpenRequest listed = new Listed(server, request, opening, session ? SshChannelTypes.SESSION : request.ChannelType, run.Answer);
			ValueTask<bool> RunInnerAsync(CancellationToken cancellationToken = default) => run.StartAsync(
				token => inner.HandleAsync(session ? new SshServerSessionOpen(server, listed) : listed, token),
				cancellationToken);

			// A forwarding target is for the forwarding policies, which the forwarding of the server asks itself.
			if (session || inner is SshServerForwardingChannel)
			{
				_ = await RunInnerAsync(cancellationToken).ConfigureAwait(false);
			}
			else if (!await server.AllowsAsync(asked, channel: null, _ => RunInnerAsync(cancellationToken), cancellationToken).ConfigureAwait(false))
			{
				throw Refused();
			}

			await run.Running.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			// One that was accepted has been counted; this is then the end of its handler.
			opening.Fail(exception);

			throw;
		}
	}

	private static SshChannelOpenException Refused() => new("Authorization refused the channel.")
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	private sealed class Listed(
		SshServerConnection server,
		ISshChannelOpenRequest request,
		SshServerOperation opening,
		string listedAs,
		Action answered) : ISshChannelOpenRequest
	{
		public ISshConnection Connection => request.Connection;

		public string ChannelType => request.ChannelType;

		public ReadOnlyMemory<byte> Data => request.Data;

		public async ValueTask<ISshChannel> AcceptAsync(SshChannelOptions? options = null, CancellationToken cancellationToken = default)
		{
			string type = listedAs;

			if (!await server.Audit.RecordAsync(SshAuditEventTypes.CHANNEL, SshAuditOutcome.Success, target: type, cancellationToken: cancellationToken)
				.ConfigureAwait(false))
			{
				throw Refused();
			}

			// Listed before the client learns of the channel.
			server.ChannelOpened(type);
			ISshChannel channel;

			try
			{
				channel = await request.AcceptAsync(options, cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				server.ChannelClosed(type);

				throw;
			}

			opening.Succeed();
			_ = channel.Closed.ContinueWith(
				_ => server.ChannelClosed(type),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			answered();

			return channel;
		}
	}
}

/// <summary>What a request names, for the policies.</summary>
/// <remarks>Specification: RFC 4254 sections 6.4 and 6.5.</remarks>
internal static class SshAuthorizationTarget
{
	/// <summary>Gets what the policies are asked about a request of a channel.</summary>
	/// <exception cref="SshException">Thrown when the fields of such a request are malformed; it is then refused.</exception>
	public static SshAuthorizationRequest Request(SshAuthenticatedUser user, ISshChannel channel, SshRequest request) => new()
	{
		Kind = SshAuthorizationKind.ChannelRequest,
		User = user,
		Connection = channel.Connection,
		ChannelType = channel.ChannelType,
		RequestName = request.Name,
		Target = Of(channel.ChannelType, request),
		Data = request.Data,
	};

	/// <summary>Gets the command line, subsystem, variable or signal a session request names, or <see langword="null"/>.</summary>
	/// <exception cref="SshException">Thrown when the fields of such a request are malformed; it is then refused.</exception>
	public static string? Of(string channelType, SshRequest request) =>
		channelType != SshChannelTypes.SESSION
			? null
			: request.Name switch
			{
				SshSessionRequestNames.EXEC => SshSessionRequests.ParseCommand(request),
				SshSessionRequestNames.SUBSYSTEM => SshSessionRequests.ParseSubsystem(request),
				SshSessionRequestNames.ENVIRONMENT => SshSessionRequests.ParseEnvironmentVariable(request).Key,
				SshSessionRequestNames.SIGNAL => SshSessionRequests.ParseSignal(request),
				_ => null,
			};
}

/// <summary>A channel request handler behind authorization.</summary>
/// <remarks>Specification: RFC 4254 section 5.4.</remarks>
internal sealed class SshAuthorizedRequestHandler(SshServerConnection server, ISshChannelRequestHandler inner) : ISshChannelRequestReplyHandler
{
	// The requests the handler was given and has yet to be told of: it is told of no other.
	private readonly ConcurrentDictionary<(ISshChannel Channel, SshRequest Request), int> _given = new();

	public string ChannelType => inner.ChannelType;

	public string RequestName => inner.RequestName;

	public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		using IDisposable work = server.Work.Enter();

		// A handler of a consumer cannot be given another command, so a key that sets one does not reach it.
		bool replaced = (request.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL
				&& SshKeyRestrictions.ForcesCommand(server.User.KeyOptions))
			|| (request.Name == SshSessionRequestNames.SUBSYSTEM && SshKeyRestrictions.ReplacesSubsystems(server.User.KeyOptions));

		SshAuthorizationRequest asked = SshAuthorizationTarget.Request(server.User, channel, request);

		if (replaced)
		{
			_ = await server.Audit.DeniedAsync(asked, cancellationToken).ConfigureAwait(false);

			return false;
		}

		// The custom slot sees a forwarding request once, as the forwarding it asks for.
		if (inner is ISshServerForwardingRequestHandler forwarding)
		{
			return await ForwardAsync(forwarding, asked, channel, request, cancellationToken).ConfigureAwait(false);
		}

		return await server.AllowsAsync(
			asked,
			channel,
			async token => await StartsAsync(asked, channel, token).ConfigureAwait(false)
				&& await GiveAsync(channel, request, token).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);
	}

	// A handler of a consumer that runs a command or a shell starts it itself.
	private async ValueTask<bool> StartsAsync(SshAuthorizationRequest asked, ISshChannel channel, CancellationToken cancellationToken = default) =>
		channel.ChannelType != SshChannelTypes.SESSION || asked.RequestName is not (SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL)
		|| await server.Audit.RecordAsync(
			SshAuditEventTypes.COMMAND,
			SshAuditOutcome.Success,
			asked.RequestName == SshSessionRequestNames.SHELL ? SshSessionRequestNames.SHELL : null,
			server.Settings.Redaction.Target(asked),
			cancellationToken).ConfigureAwait(false);

	private async ValueTask<bool> GiveAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
	{
		if (inner is ISshChannelRequestReplyHandler)
		{
			_ = _given.AddOrUpdate((channel, request), 1, static (_, count) => count + 1);
		}

		return await inner.HandleAsync(channel, request, cancellationToken).ConfigureAwait(false);
	}

	// The forwarding of the handler is judged as the server's own: the forwarding policies, the approver and the trail.
	// What cannot be recorded does not stay open.
	private async ValueTask<bool> ForwardAsync(
		ISshServerForwardingRequestHandler handler,
		SshAuthorizationRequest asked,
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		// Where middleware may refuse the forwarding, the allowance of its request waits for them.
		SshPendingAllowance allowance = new(token => SshServerRequestPipeline.RecordAllowedAsync(server, asked, token));

		// In a network process the monitor judges and records the request.
		if (server.IsJudgedByMonitor)
		{
			if (!await server.AllowsAsync(asked, channel, static _ => ValueTask.FromResult(true), cancellationToken).ConfigureAwait(false))
			{
				return false;
			}

			allowance.Withhold();
		}
		else if (!await SshServerRequestPipeline.JudgesAsync(server, asked, server.Approvals.While(channel.Closed), cancellationToken).ConfigureAwait(false)
			|| (!SshServerRequestPipeline.Observes<SshForwardingMiddlewareContext>(server)
				&& !await allowance.RecordAsync(cancellationToken).ConfigureAwait(false)))
		{
			return false;
		}

		if (handler.DescribeForwarding(channel, request) is not { } context)
		{
			_ = await allowance.RecordAsync(cancellationToken).ConfigureAwait(false);

			return false;
		}

		SshForwardingAsk ask = new(SshAuthorizationKind.ChannelRequest, request.Name, allowance);

		return await SshAuthorityForwarding.DecidesAsync(server, context, ask, cancellationToken).ConfigureAwait(false)
			&& await SshAuthorityForwarding.PassAsync(
				server,
				context,
				ask,
				token => OpenAsync(handler, context, channel, request, token),
				cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<bool> OpenAsync(
		ISshServerForwardingRequestHandler handler,
		SshForwardingContext context,
		ISshChannel channel,
		SshRequest request,
		CancellationToken cancellationToken = default)
	{
		ISshServerPendingForwarding? opened = null;

		try
		{
			opened = await handler.ForwardAsync(channel, request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// Whether it returned nothing or threw.
			if (opened is null && !cancellationToken.IsCancellationRequested)
			{
				_ = await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Failure, "listen", context.Endpoint, cancellationToken)
					.ConfigureAwait(false);
			}
		}

		if (opened is null)
		{
			return false;
		}

		await using (opened.ConfigureAwait(false))
		{
			if (!await SshAuthorityForwarding.RecordAsync(server, SshAuditOutcome.Success, "listen", opened.Binding, cancellationToken)
				.ConfigureAwait(false))
			{
				return false;
			}

			opened.Start();

			return true;
		}
	}

	public void Replied(ISshChannel channel, SshRequest request, bool succeeded)
	{
		if (inner is ISshChannelRequestReplyHandler told && Take((channel, request)))
		{
			told.Replied(channel, request, succeeded);
		}
	}

	private bool Take((ISshChannel Channel, SshRequest Request) key)
	{
		while (_given.TryGetValue(key, out int count))
		{
			if (count == 1 ? _given.TryRemove(KeyValuePair.Create(key, count)) : _given.TryUpdate(key, count - 1, count))
			{
				return true;
			}
		}

		return false;
	}
}

/// <summary>A global request handler behind authorization.</summary>
/// <remarks>Specification: RFC 4254 section 4.</remarks>
internal sealed class SshAuthorizedGlobalRequestHandler(SshServerConnection server, ISshGlobalRequestHandler inner) : ISshGlobalRequestHandler
{
	public string RequestName => inner.RequestName;

	public async ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
	{
		using IDisposable work = server.Work.Enter();

		SshAuthorizationRequest asked = new()
		{
			Kind = SshAuthorizationKind.GlobalRequest,
			User = server.User,
			Connection = connection,
			RequestName = request.Name,
			Data = request.Data,
		};

		SshRequestReply reply = new(Succeeded: false, Data: default);
		bool allowed = await server.AllowsAsync(
			asked,
			channel: null,
			async token =>
			{
				reply = await inner.HandleAsync(connection, request, token).ConfigureAwait(false);

				return true;
			},
			cancellationToken).ConfigureAwait(false);

		return allowed ? reply : new SshRequestReply(Succeeded: false, Data: default);
	}
}

/// <summary>A subsystem behind authorization. One that is refused never answers its request, which fails it.</summary>
/// <remarks>Specification: RFC 4254 section 6.5.</remarks>
internal sealed class SshAuthorizedSubsystem(SshServerConnection server, ISshSubsystem inner) : ISshSubsystem
{
	public string Name => inner.Name;

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Logged and passed on; the protocol then closes the channel.")]
	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		using IDisposable work = server.Work.Enter();
		using SshServerOperation starting = SshServerTelemetry.StartSession(SshSessionRequestNames.SUBSYSTEM);

		SshAuthorizationRequest asked = new()
		{
			Kind = SshAuthorizationKind.ChannelRequest,
			User = server.User,
			Connection = request.Connection,
			ChannelType = SshChannelTypes.SESSION,
			RequestName = SshSessionRequestNames.SUBSYSTEM,
			Target = inner.Name,
			Data = SshSessionRequests.Subsystem(inner.Name).Data,
		};

		// A request that is not answered fails, and so does one for a login whose command takes the place of a subsystem.
		if (SshKeyRestrictions.ReplacesSubsystems(server.User.KeyOptions))
		{
			return;
		}

		SshAnsweredRun run = new();

		async ValueTask ServeAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				await inner.RunAsync(new Started(request, server, starting, inner.Name, run.Answer), cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				starting.Fail(exception);
				SshServerLog.SubsystemFailed(server.Settings.Logger, SshServerTelemetry.ErrorType(exception));

				throw;
			}
		}

		_ = await server.AllowsAsync(
			asked,
			channel: null,
			async token => await server.Audit.RecordAsync(SshAuditEventTypes.SUBSYSTEM, SshAuditOutcome.Success, target: inner.Name, cancellationToken: token)
					.ConfigureAwait(false)
				&& await run.StartAsync(ServeAsync, cancellationToken).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);
		await run.Running.ConfigureAwait(false);
	}

	// The subsystem has started when it accepts its request; one that ends without doing so has not.
	private sealed class Started(
		ISshSubsystemRequest request,
		SshServerConnection server,
		SshServerOperation starting,
		string subsystem,
		Action answered) : ISshServerSubsystemRequest, ISshAccountServiceRequest, ISshServerMiddlewareSlot
	{
		public string? ServerName => server.Settings.ServerName;

		public EndPoint? RemoteEndPoint => server.RemoteEndPoint;

		public EndPoint? LocalEndPoint => server.LocalEndPoint;

		public SshMiddlewareItems Items => server.Items;

		public ValueTask<bool> PassAsync<TContext>(
			Func<TContext> context,
			Func<CancellationToken, ValueTask<bool>> next,
			Func<string?, CancellationToken, ValueTask> refused,
			CancellationToken cancellationToken = default)
			where TContext : SshServerContext =>
			SshServerRequestPipeline.PassAsync(server, context, next, refused, cancellationToken);

		public bool ServesAccount => server.RunsAsAccount;

		public ValueTask<ReadOnlyMemory<byte>?> AskAsync(ReadOnlyMemory<byte> operation, CancellationToken cancellationToken = default) =>
			server.Authority is not SshRemoteAuthority monitor
				? ValueTask.FromResult<ReadOnlyMemory<byte>?>(null)
				: server.Settings.AccountServices.Any(service => service.SubsystemName == subsystem && !service.UsesAccountProcess)
					? monitor.AskServiceAsync(subsystem, operation, cancellationToken)
					: monitor.AskFilesAsync(operation, cancellationToken);

		public ISshConnection Connection => request.Connection;

		public SshAuthenticatedUser User => server.User;

		public IReadOnlyList<ISshPathPolicy> PathPolicies => server.Settings.PathPolicies;

		public ISshApprover Approver => server.Approvals;

		public ISshAuditRecorder Audit => server.Audit;

		public async ValueTask<ISshChannel> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			starting.Succeed();
			answered();

			return channel;
		}
	}
}
