// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Builds the governance filters of a credential domain (the audit filter and the approval filter) from the sinks and the hooks that were registered, and puts them in front of the filters that plugins registered.
/// </summary>
/// <remarks>
/// <para>
/// The sinks and the hooks are shared by every domain, so a client of any domain gets filters over the same ones; the options of the domain give each filter its bound. A container without an audit sink or without a hook gives
/// no such filter at all, and the pipeline of the client is then what it always was. The client puts its own telemetry filter in front of everything that <see cref="ComposeFilters"/> returns.
/// </para>
/// </remarks>
internal static class GovernanceServices
{
	/// <summary>Creates the audit filter of a credential domain.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="options">The options of the domain, which give the bound for a sink and what the filter does when a sink fails (<see cref="NetTillerOptions.AuditFailureMode"/>).</param>
	/// <param name="timeProvider">The clock of the filter.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/>.</param>
	/// <returns>The filter, or <see langword="null"/> when no audit sink was registered. It gives the failures that are not
	/// exceptions of NetTiller the category that the failure classifiers of the container give them, and it numbers its
	/// events from the counter that the container shares between its credential domains.</returns>
	internal static AuditOperationFilter? CreateAuditFilter(IServiceProvider provider, NetTillerOptions options, TimeProvider timeProvider, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		IAuditSink[] sinks = [.. provider.GetServices<IAuditSink>()];
		return sinks.Length == 0
			? null
			: new AuditOperationFilter(sinks, timeProvider, options.SessionCloseTimeout, logger, provider.GetService<FailureClassifierChain>(), options.AuditFailureMode, provider.GetService<AuditSequence>());
	}

	/// <summary>Creates the approval filter of a credential domain.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="options">The options of the domain, which give the time a hook has to answer.</param>
	/// <param name="timeProvider">The clock of the timeout.</param>
	/// <returns>The filter, or <see langword="null"/> when no approval hook was registered.</returns>
	internal static ApprovalOperationFilter? CreateApprovalFilter(IServiceProvider provider, NetTillerOptions options, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		IApprovalHook[] hooks = [.. provider.GetServices<IApprovalHook>()];
		return hooks.Length == 0 ? null : new ApprovalOperationFilter(hooks, timeProvider, options.ApprovalTimeout);
	}

	/// <summary>Puts the governance filters in front of the filters that plugins registered.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <param name="options">The options of the domain.</param>
	/// <param name="timeProvider">The clock of the filters.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/>.</param>
	/// <returns>
	/// The filters of the client, outermost first, without the telemetry filter that the client puts in front: the audit filter (when an audit sink is registered), then the approval filter (when an approval hook is registered), then the
	/// registered <see cref="INetTillerOperationFilter"/> instances in registration order. The audit filter is outside the approval filter so that a denial is audited, and the approval filter is in front of the registered
	/// filters, whatever the order of the registrations, so that a denied operation never reaches a slower filter.
	/// </returns>
	internal static IReadOnlyList<INetTillerOperationFilter> ComposeFilters(IServiceProvider provider, NetTillerOptions options, TimeProvider timeProvider, ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		List<INetTillerOperationFilter> filters = [];
		if (CreateAuditFilter(provider, options, timeProvider, logger) is { } audit)
		{
			filters.Add(audit);
		}

		if (CreateApprovalFilter(provider, options, timeProvider) is { } approval)
		{
			filters.Add(approval);
		}

		filters.AddRange(provider.GetServices<INetTillerOperationFilter>());
		return filters;
	}

	/// <summary>Composes the session write gates that were registered into the one gate that the sessions of the container are given.</summary>
	/// <param name="provider">The service provider of the application.</param>
	/// <returns>
	/// <see langword="null"/> when no gate was registered, so that a session asks nothing and pays one null check for each write; the gate itself when there is exactly one; else a <see cref="CompositeSessionWriteGate"/> that asks them
	/// in registration order. A session fails closed on whatever it is given (see <see cref="SessionWriteGates"/>), so a single gate needs no wrapper.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	internal static ISessionWriteGate? ComposeWriteGate(IServiceProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);

		ISessionWriteGate[] gates = [.. provider.GetServices<ISessionWriteGate>()];
		return gates.Length switch
		{
			0 => null,
			1 => gates[0],
			_ => new CompositeSessionWriteGate(gates),
		};
	}
}
