// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Server.Middleware;

namespace GoldBull.Ssh.Middleware;

/// <summary>
/// Logs everything the server is asked: it handles the base context, so it runs for every context derived from it.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The middleware pipeline builds it.")]
internal sealed class ServerLog : ISshServerMiddleware<SshServerContext>
{
	/// <inheritdoc/>
	public async ValueTask InvokeAsync(SshServerContext context, SshMiddlewareNext<SshServerContext> next, CancellationToken cancellationToken = default)
	{
		string asked = context switch
		{
			SshConnectionMiddlewareContext => "connection",
			SshLoginMiddlewareContext login => $"login of {login.User.UserName} ({string.Join(", ", login.Methods)})",
			SshCommandMiddlewareContext command => $"command '{command.Command}' of {command.User.UserName}",
			SshRequestMiddlewareContext request => $"{request.Kind} of {request.User.UserName}",
			_ => context.GetType().Name,
		};
		Console.WriteLine($"  server log: {asked}");
		await next(context, cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// Refuses commands that remove files. Returning without calling <c>next</c> refuses.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The middleware pipeline builds it.")]
internal sealed class CommandGuard : ISshServerMiddleware<SshCommandMiddlewareContext>
{
	/// <inheritdoc/>
	public async ValueTask InvokeAsync(
		SshCommandMiddlewareContext context,
		SshMiddlewareNext<SshCommandMiddlewareContext> next,
		CancellationToken cancellationToken = default)
	{
		if (context.Command.StartsWith("rm ", StringComparison.Ordinal))
		{
			return;
		}

		await next(context, cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// Lets each user run a number of commands. One instance serves every connection, so its counts are thread safe.
/// </summary>
/// <remarks>
/// A real limit would start again after a time window; this one never does, so that the sample does not depend on a clock.
/// </remarks>
internal sealed class CommandLimit(int maximum) : ISshServerMiddleware<SshCommandMiddlewareContext>
{
	private readonly ConcurrentDictionary<string, int> _runs = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public async ValueTask InvokeAsync(
		SshCommandMiddlewareContext context,
		SshMiddlewareNext<SshCommandMiddlewareContext> next,
		CancellationToken cancellationToken = default)
	{
		if (_runs.AddOrUpdate(context.User.UserName, 1, static (_, runs) => runs + 1) > maximum)
		{
			return;
		}

		await next(context, cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>
/// Keeps the refusals that middleware caused, of a server or of a client.
/// </summary>
internal sealed class RefusalAudit : ISshAuditSink
{
	private readonly ConcurrentQueue<string> _refusals = new();

	/// <summary>Gets the refusals that are recorded.</summary>
	/// <value>The oldest first; a copy.</value>
	public IReadOnlyList<string> Refusals => [.. _refusals];

	/// <inheritdoc/>
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		if (auditEvent.Outcome == SshAuditOutcome.Denied && auditEvent.Properties.TryGetValue("middleware", out string? middleware))
		{
			_refusals.Enqueue($"{auditEvent.Type} denied by {middleware}: {auditEvent.Target}");
		}

		return ValueTask.CompletedTask;
	}
}
