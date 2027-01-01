// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Middleware;

// A middleware of a test, which notes what it is asked about and then passes, refuses or does what it is told.
internal sealed class Probe<TContext> : ISshServerMiddleware<TContext>
	where TContext : SshServerContext
{
	public ConcurrentQueue<TContext> Seen { get; } = new();

	public Func<TContext, bool> Refuses { get; set; } = static _ => false;

	/// <summary>Gets or sets what is done in place of passing and refusing.</summary>
	public Func<TContext, SshMiddlewareNext<TContext>, CancellationToken, ValueTask>? Behaves { get; set; }

	public async ValueTask InvokeAsync(TContext context, SshMiddlewareNext<TContext> next, CancellationToken cancellationToken = default)
	{
		Seen.Enqueue(context);

		if (Behaves is not null)
		{
			await Behaves(context, next, cancellationToken).ConfigureAwait(false);
		}
		else if (!Refuses(context))
		{
			await next(context, cancellationToken).ConfigureAwait(false);
		}
	}
}

internal static class Probes
{
	public const string NAME = "probe";

	/// <summary>Gets the name a denial has of the middleware registered as <paramref name="name"/>.</summary>
	public static string Named(string name = NAME) => ServerHost.OWNER + "/" + name;

	public static ISshServerBuilder AddProbe(this ISshServerBuilder builder, ISshServerMiddleware probe, string name = NAME) =>
		builder.AddMiddleware(ServerHost.OWNER, name, probe);

	/// <summary>Gets the events that say a middleware refused.</summary>
	public static IReadOnlyList<SshAuditEvent> Refusals(this Trail trail, string name = NAME) =>
	[
		.. trail.Written.Where(written => written.Type == SshAuditEventTypes.POLICY_DECISION && written.Outcome == SshAuditOutcome.Denied
			&& written.Properties.TryGetValue("middleware", out string? middleware) && middleware == Named(name)),
	];
}
