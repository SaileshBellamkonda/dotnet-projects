// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Protocol.Middleware;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Hosting;

// The order in which a server judges what a client asks for: a drain, the key restrictions, the policies with their
// approval, the custom slot, and then what records the request or does it. Each stage says what it applies to, and only
// the custom slot is common to every request. A check that one path alone has stays on that path, ahead of the slot.
// What follows the slot is its next, which returns once the request is answered.
// Specification: none (GoldBull design).
internal static class SshServerRequestPipeline
{
	/// <summary>The property of a denial that names the middleware that refused.</summary>
	public const string MIDDLEWARE_PROPERTY = "middleware";

	/// <summary>Whether a drain refuses an open: what starts a session, and nothing else. Nothing is recorded for it.</summary>
	/// <param name="server">The connection that asks.</param>
	/// <param name="channelType">The type of the channel.</param>
	/// <param name="session">Whether the channel is served as a session, whatever its type is named.</param>
	public static bool Drains(SshServerConnection server, string channelType, bool session) =>
		server.Draining && (session || channelType == SshChannelTypes.SESSION);

	/// <summary>Runs every stage over a request.</summary>
	/// <param name="server">The connection that asks.</param>
	/// <param name="request">What is asked for.</param>
	/// <param name="approver">What approves a request that a policy holds.</param>
	/// <param name="next">What does the request; its answer is that of the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public static async ValueTask<bool> AllowsAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		ISshApprover approver,
		Func<CancellationToken, ValueTask<bool>> next,
		CancellationToken cancellationToken = default) =>
		await JudgesAsync(server, request, approver, cancellationToken).ConfigureAwait(false)
		&& await PassAsync(
			server,
			request,
			async token => await RecordAllowedAsync(server, request, token).ConfigureAwait(false) && await next(token).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);

	/// <summary>Asks the key restrictions, the policies and the approver, and records a denial.</summary>
	public static async ValueTask<bool> JudgesAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		ISshApprover approver,
		CancellationToken cancellationToken = default)
	{
		bool allowed = await server.Settings.Authorization.AllowsAsync(request, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await server.Audit.DeniedAsync(request, cancellationToken).ConfigureAwait(false);
		}

		return allowed;
	}

	/// <summary>Judges a command that a key sets, which the policies alone are asked about, and records a denial.</summary>
	public static async ValueTask<bool> JudgesForcedCommandAsync(
		SshServerConnection server,
		SshAuthorizationRequest runs,
		ISshApprover approver,
		CancellationToken cancellationToken = default)
	{
		bool allowed = await server.Settings.Authorization.AllowsForcedCommandAsync(runs, approver, cancellationToken).ConfigureAwait(false);

		if (!allowed)
		{
			_ = await server.Audit.DeniedAsync(runs, cancellationToken).ConfigureAwait(false);
		}

		return allowed;
	}

	/// <summary>Judges one thing an attach asks for, and records a denial; a policy that fails leaves no event.</summary>
	/// <remarks>An approval that waits is given up when the attaching connection ends.</remarks>
	public static async ValueTask<SshSessionAttachDecision> JudgesAttachAsync(
		SshServerConnection attaching,
		ISshConnection connection,
		SshAuthorizationRequest asked,
		bool forced,
		CancellationToken cancellationToken = default)
	{
		SshSessionAttachDecision decision = await attaching.Settings.Authorization
			.JudgeAsync(asked, attaching.Approvals.While(connection.Closed), forced, cancellationToken)
			.ConfigureAwait(false);

		if (decision is SshSessionAttachDecision.Refused or SshSessionAttachDecision.NotApproved)
		{
			_ = await attaching.Audit.DeniedAsync(asked, cancellationToken).ConfigureAwait(false);
		}

		return decision;
	}

	/// <summary>Records an allowance where what is allowed leaves no event of its own.</summary>
	/// <returns><see langword="false"/> when it cannot be recorded, and so is not allowed.</returns>
	public static ValueTask<bool> RecordAllowedAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		CancellationToken cancellationToken = default) =>
		HasEventOfItsOwn(request) ? ValueTask.FromResult(true) : server.Audit.AllowedAsync(request, cancellationToken);

	/// <summary>Gets whether any middleware runs for a context type.</summary>
	public static bool Observes<TContext>(SshServerConnection server)
		where TContext : SshServerContext => Slot<TContext>(server) is not null;

	/// <summary>The custom slot of a request, over the context of what the request asks for.</summary>
	/// <returns><see langword="false"/> when a middleware refused, which is recorded, or what follows says so.</returns>
	public static ValueTask<bool> PassAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		Func<CancellationToken, ValueTask<bool>> next,
		CancellationToken cancellationToken = default)
	{
		ValueTask RecordRefusalAsync(string? middleware, CancellationToken cancellationToken = default) =>
			RefusedAsync(server, request, middleware, cancellationToken);

		if (request.Kind == SshAuthorizationKind.ChannelRequest && request.ChannelType == SshChannelTypes.SESSION)
		{
			switch (request.RequestName)
			{
				case SshSessionRequestNames.EXEC:
					return PassAsync(
						server,
						() => SshServerMiddlewareContexts.Command(server, request, request.Target ?? string.Empty, forced: false, terminal: null),
						next,
						RecordRefusalAsync,
						cancellationToken);
				case SshSessionRequestNames.SHELL:
					return PassAsync(server, () => SshServerMiddlewareContexts.Shell(server, request, terminal: null, environment: null), next, RecordRefusalAsync, cancellationToken);
				case SshSessionRequestNames.SUBSYSTEM:
					return PassAsync(server, () => SshServerMiddlewareContexts.Subsystem(server, request, request.Target ?? string.Empty), next, RecordRefusalAsync, cancellationToken);
				default:
					break;
			}
		}

		return PassAsync(server, () => SshServerMiddlewareContexts.Request(server, request), next, RecordRefusalAsync, cancellationToken);
	}

	/// <summary>
	/// The custom slot, after every built-in judge and before what records or does the request. With no middleware of the
	/// context it is what follows.
	/// </summary>
	/// <param name="server">The connection that asks.</param>
	/// <param name="context">Makes what the middleware are told.</param>
	/// <param name="next">What follows the slot.</param>
	/// <param name="refused">Records the refusal of the named middleware.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="false"/> when a middleware refused, or what follows says so.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed by whichever comes first, next or the end of the slot.")]
	public static async ValueTask<bool> PassAsync<TContext>(
		SshServerConnection server,
		Func<TContext> context,
		Func<CancellationToken, ValueTask<bool>> next,
		Func<string?, CancellationToken, ValueTask> refused,
		CancellationToken cancellationToken = default)
		where TContext : SshServerContext
	{
		if (Slot<TContext>(server) is not { } pipeline)
		{
			return await next(cancellationToken).ConfigureAwait(false);
		}

		// What a terminate or a drain waits for, and what keeps the connection from ending as idle while nothing is decided.
		using IDisposable work = server.Work.Enter();
		ISshIdleHold? pending = server.HoldIdle();
		bool answer = false;
		SshMiddlewareResult result;

		try
		{
			result = await pipeline.RunAsync(
				context(),
				async (_, token) =>
				{
					Interlocked.Exchange(ref pending, null)?.Dispose();
					answer = await next(token).ConfigureAwait(false);
				},
				server.Settings.MiddlewareTimeLimit,
				cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Interlocked.Exchange(ref pending, null)?.Dispose();
		}

		if (result.Outcome == SshMiddlewareOutcome.Allowed)
		{
			return answer;
		}

		await refused(result.Middleware, cancellationToken).ConfigureAwait(false);

		return false;
	}

	/// <summary>The custom slot of a connection that passed admission, which a handshake timeout of its own bounds.</summary>
	/// <param name="server">The connection, whose address is the one the carrier layers name.</param>
	/// <param name="next">What records that the connection is accepted.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns how the middleware ended.</returns>
	public static async ValueTask<SshMiddlewareResult> PassConnectionAsync(
		SshServerConnection server,
		Func<CancellationToken, ValueTask> next,
		CancellationToken cancellationToken = default)
	{
		if (Slot<SshConnectionMiddlewareContext>(server) is not { } pipeline)
		{
			await next(cancellationToken).ConfigureAwait(false);

			return new SshMiddlewareResult(SshMiddlewareOutcome.Allowed);
		}

		TimeSpan limit = server.Settings.Limits.HandshakeTimeout;

		return await pipeline.RunAsync(
			SshServerMiddlewareContexts.Connection(server),
			(_, token) => next(token),
			limit == Timeout.InfiniteTimeSpan ? null : limit,
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>The custom slot of a login, which the time limit of the authentication bounds.</summary>
	public static async ValueTask<SshMiddlewareResult> PassLoginAsync(
		SshServerConnection server,
		SshAuthenticatedUser user,
		CancellationToken cancellationToken = default) =>
		Slot<SshLoginMiddlewareContext>(server) is { } pipeline
			? await pipeline.RunAsync(SshServerMiddlewareContexts.Login(server, user), static (_, _) => ValueTask.CompletedTask, cancellationToken: cancellationToken)
				.ConfigureAwait(false)
			: new SshMiddlewareResult(SshMiddlewareOutcome.Allowed);

	/// <summary>Records that a middleware refused what was asked for.</summary>
	public static async ValueTask RefusedAsync(
		SshServerConnection server,
		SshAuthorizationRequest request,
		string? middleware,
		CancellationToken cancellationToken = default) =>
		_ = await server.Audit.DeniedAsync(request, middleware, cancellationToken).ConfigureAwait(false);

	/// <summary>Gets the composed middleware of a context type, or <see langword="null"/> when there is none.</summary>
	public static SshMiddlewarePipeline<TContext>? Slot<TContext>(SshServerConnection server)
		where TContext : SshServerContext =>
		server.Settings.Middleware?.For<TContext>(server.Settings.ServerName) is { IsEmpty: false } pipeline ? pipeline : null;

	// An accepted channel, a command, a shell and a subsystem are recorded as such where they start.
	private static bool HasEventOfItsOwn(SshAuthorizationRequest request) => request.Kind switch
	{
		SshAuthorizationKind.ChannelOpen => true,
		SshAuthorizationKind.ChannelRequest => request.ChannelType == SshChannelTypes.SESSION
			&& request.RequestName is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM,
		_ => false,
	};
}
