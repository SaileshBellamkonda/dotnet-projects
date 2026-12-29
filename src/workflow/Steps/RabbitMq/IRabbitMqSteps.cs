// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>Workflow steps that publish to a RabbitMQ broker, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>rabbitmq</c>. Its settings are <c>Host</c>, <c>Port</c>, <c>VirtualHost</c>, <c>Tls</c>,
/// <c>Auth:UserName</c> and <c>Auth:Password</c>.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/RabbitMq/Publish</c>.
/// </para>
/// </remarks>
public interface IRabbitMqSteps
{
	/// <summary>Publishes a message and waits until the broker has confirmed and routed it.</summary>
	/// <param name="request">The connection, the destination and the message.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the destination and the message id.</returns>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or the destination is not allowed (before any connection), the connection cannot be used, or the broker does
	/// not confirm or cannot route the message.
	/// </exception>
	/// <remarks>A retried step publishes the message again, so delivery is at least once.</remarks>
	[Step(Name = "RabbitMq/Publish", Version = "V1", Label = "Publish a RabbitMQ message",
		Description = "Publishes a message to a RabbitMQ exchange or queue and waits for the broker to confirm it.", ConnectionsMarked = true)]
	Task<RabbitMqPublishResultV1> PublishAsync(RabbitMqPublishRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
