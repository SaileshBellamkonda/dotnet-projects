// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;

using GoldBull.Ssh.Protocol.Middleware;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A middleware that records what it is asked and passes it on unless told otherwise.</summary>
internal sealed class Probe<TContext> : ISshClientMiddleware<TContext>
	where TContext : SshClientContext
{
	private readonly ConcurrentQueue<TContext> _calls = new();

	public IReadOnlyList<TContext> Calls => [.. _calls];

	public Func<TContext, SshMiddlewareNext<TContext>, CancellationToken, ValueTask> Behaviour { get; set; } =
		static (context, next, cancellationToken) => next(context, cancellationToken);

	/// <summary>Makes it refuse by not calling next.</summary>
	public void Refuse() => Behaviour = static (_, _, _) => ValueTask.CompletedTask;

	public ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
	{
		_calls.Enqueue(context);

		return Behaviour(context, next, cancellationToken);
	}
}

/// <summary>Keeps every audit event.</summary>
internal sealed class AuditLog : ISshAuditSink
{
	private readonly ConcurrentQueue<SshAuditEvent> _events = new();

	public IReadOnlyList<SshAuditEvent> Events => [.. _events];

	public IReadOnlyList<SshAuditEvent> Of(string type) => [.. _events.Where(item => item.Type == type)];

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		_events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}
}
