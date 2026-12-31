// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Middleware;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// Asks the middleware of a client about one connection and what is done on it, and records what it refuses. What is
/// asked for is carried out by the last step of the pipeline, so nothing of a refused request is recorded as done or sent.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshClientGate(SshClientMiddlewarePipelines pipelines, string? clientName, SshClientIdentity identity, SshClientAudit audit)
{
	/// <summary>The property of a denial that names the middleware.</summary>
	public const string MIDDLEWARE_PROPERTY = "middleware";

	public string? ClientName => clientName;

	public SshClientIdentity Identity => identity;

	public SshMiddlewareItems Items { get; } = new();

	public ValueTask<TResult> ConnectAsync<TResult>(
		int hop,
		bool callHome,
		Func<CancellationToken, ValueTask<TResult>> connect,
		CancellationToken cancellationToken = default) =>
		RunAsync(
			new SshConnectMiddlewareContext { ClientName = clientName, Identity = identity, Items = Items, Hop = hop, CallHome = callHome },
			connect,
			static () => Denied(SshAuditEventTypes.CONNECTION, action: null, target: null),
			static middleware => new SshClientMiddlewareRefusedException { Middleware = middleware },
			cancellationToken);

	/// <summary>Asks about a channel that forwards nothing.</summary>
	/// <param name="channelType">The type the channel has on this side.</param>
	/// <param name="wireType">The type it is opened with, which the audit names.</param>
	/// <param name="open">Records and opens the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public ValueTask<TResult> OpenChannelAsync<TResult>(
		string channelType,
		string wireType,
		Func<CancellationToken, ValueTask<TResult>> open,
		CancellationToken cancellationToken = default) =>
		RunAsync(
			new SshOperationMiddlewareContext
			{
				ClientName = clientName,
				Identity = identity,
				Items = Items,
				Kind = SshClientOperationKind.ChannelOpen,
				ChannelType = channelType,
			},
			open,
			() => Denied(SshAuditEventTypes.CHANNEL, action: null, wireType),
			Prohibited,
			cancellationToken);

	/// <summary>Asks about a forwarding: a channel that connects, or a request to listen.</summary>
	/// <param name="description">What is forwarded.</param>
	/// <param name="channelType">The type of the channel, or <see langword="null"/> for a request to listen.</param>
	/// <param name="denied">Makes the event of a refusal.</param>
	/// <param name="forward">Records and carries out the forwarding.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public ValueTask<TResult> ForwardAsync<TResult>(
		SshClientForwardingDescription description,
		string? channelType,
		Func<SshAuditEvent> denied,
		Func<CancellationToken, ValueTask<TResult>> forward,
		CancellationToken cancellationToken = default) =>
		RunAsync(
			new SshClientForwardingMiddlewareContext
			{
				ClientName = clientName,
				Identity = identity,
				Items = Items,
				Kind = SshClientOperationKind.Forwarding,
				ChannelType = channelType,
				ForwardingKind = description.Kind,
				Direction = description.Direction,
				Target = description.Target,
			},
			forward,
			denied,
			Prohibited,
			cancellationToken);

	/// <summary>Asks about a request of a session channel; one that starts nothing is carried out without asking.</summary>
	/// <param name="request">The request.</param>
	/// <param name="terminal">The terminal the channel was given, or <see langword="null"/>.</param>
	/// <param name="send">Records and sends the request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	public ValueTask<bool> StartAsync(
		SshRequest request,
		SshTerminalRequest? terminal,
		Func<CancellationToken, ValueTask<bool>> send,
		CancellationToken cancellationToken = default)
	{
		switch (request.Name)
		{
			case SshSessionRequestNames.EXEC:
				string command = SshSessionRequests.ParseCommand(request);

				return RunAsync(
					new SshClientCommandMiddlewareContext
					{
						ClientName = clientName,
						Identity = identity,
						Items = Items,
						Kind = SshClientOperationKind.Command,
						ChannelType = SshChannelTypes.SESSION,
						Command = command,
						Terminal = terminal,
					},
					send,
					() => Denied(SshAuditEventTypes.COMMAND, action: null, audit.Stored(command)),
					Prohibited,
					cancellationToken);
			case SshSessionRequestNames.SHELL:
				return RunAsync(
					new SshClientShellMiddlewareContext
					{
						ClientName = clientName,
						Identity = identity,
						Items = Items,
						Kind = SshClientOperationKind.Shell,
						ChannelType = SshChannelTypes.SESSION,
						Terminal = terminal,
					},
					send,
					static () => Denied(SshAuditEventTypes.COMMAND, SshSessionRequestNames.SHELL, target: null),
					Prohibited,
					cancellationToken);
			case SshSessionRequestNames.SUBSYSTEM:
				string subsystem = SshSessionRequests.ParseSubsystem(request);

				return RunAsync(
					new SshClientSubsystemMiddlewareContext
					{
						ClientName = clientName,
						Identity = identity,
						Items = Items,
						Kind = SshClientOperationKind.Subsystem,
						ChannelType = SshChannelTypes.SESSION,
						SubsystemName = subsystem,
					},
					send,
					() => Denied(SshAuditEventTypes.SUBSYSTEM, action: null, subsystem),
					Prohibited,
					cancellationToken);
			default:
				return send(cancellationToken);
		}
	}

	/// <summary>Makes the event of a refused request to listen.</summary>
	public static SshAuditEvent DeniedListen(string? target) => Denied(SshAuditEventTypes.FORWARDING, "listen", target);

	/// <summary>Makes the event of a refused channel.</summary>
	public static SshAuditEvent DeniedChannel(string wireType) => Denied(SshAuditEventTypes.CHANNEL, action: null, wireType);

	private static SshAuditEvent Denied(string type, string? action, string? target) =>
		new() { Type = type, Time = default, Outcome = SshAuditOutcome.Denied, Action = action, Target = target };

	// The inner exception tells a refusal of this client from one of the server.
	private static SshException Prohibited(string? middleware) => new SshChannelOpenException(
		"A middleware of the client refused the operation.",
		new SshClientMiddlewareRefusedException("A middleware of the client refused the operation.") { Middleware = middleware })
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	/// <summary>Asks about an operation another library carries out on a channel of this connection.</summary>
	public ValueTask<TResult> PassAsync<TContext, TResult>(
		Func<TContext> context,
		Func<CancellationToken, ValueTask<TResult>> operation,
		Func<SshAuditEvent> denied,
		Func<string?, SshException> refusal,
		CancellationToken cancellationToken = default)
		where TContext : SshClientContext =>
		pipelines.For<TContext>(clientName).IsEmpty
			? operation(cancellationToken)
			: RunAsync(context(), operation, denied, refusal, cancellationToken);

	private async ValueTask<TResult> RunAsync<TContext, TResult>(
		TContext context,
		Func<CancellationToken, ValueTask<TResult>> operation,
		Func<SshAuditEvent> denied,
		Func<string?, SshException> refusal,
		CancellationToken cancellationToken = default)
		where TContext : SshClientContext
	{
		SshMiddlewarePipeline<TContext> pipeline = pipelines.For<TContext>(clientName);

		if (pipeline.IsEmpty)
		{
			return await operation(cancellationToken).ConfigureAwait(false);
		}

		// Set before the pipeline says allowed: it says so only once the operation has completed.
		TResult result = default!;
		SshMiddlewareResult outcome = await pipeline
			.RunAsync(context, async (_, token) => result = await operation(token).ConfigureAwait(false), timeLimit: null, cancellationToken)
			.ConfigureAwait(false);

		if (outcome.Outcome == SshMiddlewareOutcome.Allowed)
		{
			return result;
		}

		// A refusal stands whether or not it can be recorded.
		_ = await audit.RecordAsync(
			denied() with
			{
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { [MIDDLEWARE_PROPERTY] = outcome.Middleware ?? string.Empty },
			},
			CancellationToken.None).ConfigureAwait(false);

		throw refusal(outcome.Middleware);
	}
}

/// <summary>What a forwarding forwards, as the middleware is told it.</summary>
internal readonly record struct SshClientForwardingDescription(
	SshForwardingKind Kind,
	SshForwardingOperation Direction,
	SshForwardingEndpoint? Target);
