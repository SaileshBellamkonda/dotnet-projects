// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>Workflow steps that produce to Apache Kafka, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>kafka</c> with these settings:
/// </para>
/// <list type="bullet">
/// <item><description><c>BootstrapServers</c>: the brokers to reach first, as <c>host:port</c> separated by commas.</description></item>
/// <item><description><c>SecurityProtocol</c>: <c>Ssl</c> (the default), <c>SaslSsl</c>, <c>Plaintext</c> or <c>SaslPlaintext</c>.</description></item>
/// <item><description><c>SaslMechanism</c>: <c>PLAIN</c>, <c>SCRAM-SHA-256</c> or <c>SCRAM-SHA-512</c>, for the two SASL protocols.</description></item>
/// <item><description><c>User</c> and <c>Password</c>: the SASL account; the password is read as a secret.</description></item>
/// </list>
/// <para>
/// <c>Plaintext</c> and <c>SaslPlaintext</c> use no TLS and need <see cref="KafkaStepOptions.AllowPlaintext"/>.
/// </para>
/// <para>
/// A connection that names no <c>AllowedSteps</c> can be used by the steps and consumers of this library only.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/Kafka/Produce</c>.
/// </para>
/// </remarks>
public interface IKafkaSteps
{
	/// <summary>Produces a record to a topic and waits until the cluster has persisted it.</summary>
	/// <param name="request">The connection, the topic and the record.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns where the record was written.</returns>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or the topic is not allowed (before any connection), the connection cannot be used, or the cluster does not
	/// persist the record.
	/// </exception>
	/// <remarks>A retried step produces the record again, so a consumer of the topic has to accept the same message id twice.</remarks>
	[Step(Name = "Kafka/Produce", Version = "V1", Label = "Produce a Kafka record",
		Description = "Produces a record to a Kafka topic and waits for the cluster to persist it.", ConnectionsMarked = true)]
	Task<KafkaProduceResultV1> ProduceV1Async(KafkaProduceRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
