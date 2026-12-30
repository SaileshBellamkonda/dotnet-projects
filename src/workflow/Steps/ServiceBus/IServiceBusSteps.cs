// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Workflow steps that send to Azure Service Bus, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>servicebus</c>. It has either <c>ConnectionString</c>, or <c>Namespace</c>, the fully
/// qualified name of the namespace, with a <c>TokenCredential</c> that the host registers as a keyed service under the name of the
/// connection. A connection string with <c>UseDevelopmentEmulator=true</c> uses no TLS and needs
/// <see cref="ServiceBusStepOptions.AllowPlaintext"/>.
/// </para>
/// <para>
/// A connection that names no <c>AllowedSteps</c> can be used by the steps and consumers of this library only.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/ServiceBus/Send</c>.
/// </para>
/// </remarks>
public interface IServiceBusSteps
{
	/// <summary>Sends a message to a queue or a topic and waits until the service has accepted it.</summary>
	/// <param name="request">The connection, the destination and the message.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and the message id.</returns>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or the destination is not allowed (before any connection), the connection cannot be used, or the service does
	/// not accept the message.
	/// </exception>
	/// <remarks>
	/// A retried step sends the message again, so delivery is at least once unless the queue or topic detects duplicates by the message id.
	/// </remarks>
	[Step(Name = "ServiceBus/Send", Version = "V1", Label = "Send a Service Bus message",
		Description = "Sends a message to an Azure Service Bus queue or topic and waits for the service to accept it.", ConnectionsMarked = true)]
	Task<ServiceBusSendResultV1> SendV1Async(ServiceBusSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
