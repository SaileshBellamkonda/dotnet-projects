// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Orchestrations;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Provides the extensions that register the ITSM orchestrations with a Durable Task worker.
/// </summary>
/// <remarks>
/// The orchestrations reference the ITSM activities only through their interface (<see cref="ITicketDedupActivities"/>). Register an implementation of it on the same worker, for example with
/// <see cref="ServiceNowDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddITSMServiceNowTicketDedupActivities"/>, once per ITSM instance (service key) that a <see cref="TicketDedupInputV1.ServiceKey"/> can name.
/// </remarks>
public static class ServiceNowDTFxDurableTaskWorkerBuilderExtensions
{
	/// <summary>
	/// Registers the default ticket-dedup orchestration (<see cref="ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME"/>) with the worker.
	/// </summary>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	public static IDurableTaskWorkerBuilder AddITSMTicketDedupOrchestration(this IDurableTaskWorkerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.Services.AddJsonLogic();
		return builder.AddAnnotatedOrchestrationsFrom(typeof(TicketDedupOrchestration));
	}

	/// <summary>
	/// Registers a ticket-dedup orchestration that a consumer derived from <see cref="TicketDedupOrchestrationBase{TInput}"/> with the worker.
	/// </summary>
	/// <typeparam name="TOrchestration">The orchestration class. It must be concrete and carry its own <c>[Orchestration]</c> attribute, with a name and version other than those of the default.</typeparam>
	/// <param name="builder">The worker builder.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <remarks>
	/// Call it instead of, or next to, <see cref="AddITSMTicketDedupOrchestration(IDurableTaskWorkerBuilder)"/>. Both can be registered on one worker, because they have different names.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><typeparamref name="TOrchestration"/> is abstract, or does not carry an <c>[Orchestration]</c> attribute itself. The base classes carry none on purpose, and
	/// an attribute is not read from a base class, so a derived class that forgets its own would never run.</exception>
	public static IDurableTaskWorkerBuilder AddITSMTicketDedupOrchestration<TOrchestration>(this IDurableTaskWorkerBuilder builder)
		where TOrchestration : TaskOrchestration
	{
		ArgumentNullException.ThrowIfNull(builder);

		Type type = typeof(TOrchestration);
		if (type.IsAbstract)
		{
			throw new InvalidOperationException($"{type.Name} is abstract; register a concrete orchestration class.");
		}

		if (type.GetCustomAttribute<OrchestrationAttribute>(inherit: false) is null)
		{
			throw new InvalidOperationException($"{type.Name} must carry its own [Orchestration] attribute with a name and version; the ticket-dedup base classes have none, and an attribute is not read from a base class.");
		}

		builder.Services.AddJsonLogic();
		return builder.AddAnnotatedOrchestrationsFrom(type);
	}
}
