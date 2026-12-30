// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>Workflow steps that send to Amazon SQS, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>sqs</c> with these settings:
/// </para>
/// <list type="bullet">
/// <item><description><c>Region</c>: the AWS region of the queues. Needed without a <c>ServiceUrl</c>.</description></item>
/// <item><description><c>ServiceUrl</c>: the address of an SQS compatible service, without a path or a user.</description></item>
/// <item><description><c>Auth:AccessKeyId</c> and <c>Auth:SecretAccessKey</c>: the access key, both read as secrets. Without both, the default credential chain of the AWS SDK is used.</description></item>
/// </list>
/// <para>
/// A <c>ServiceUrl</c> that starts with <c>http:</c> uses no TLS and needs <see cref="SqsStepOptions.AllowPlaintext"/>.
/// </para>
/// <para>
/// A connection that names no <c>AllowedSteps</c> can be used by the steps and consumers of this library only.
/// </para>
/// <para>
/// A request names a queue, never an address. The service is asked for the address of that name, and only its path is used, at the address of the
/// connection. The allow list holds queue names.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/Sqs/Send</c>.
/// </para>
/// </remarks>
public interface ISqsSteps
{
	/// <summary>Sends a message to a queue and waits for the message id of the service.</summary>
	/// <param name="request">The connection, the queue and the message.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the ids of the sent message.</returns>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or the queue is not allowed (before any connection), the connection cannot be used, or the service returns no
	/// message id.
	/// </exception>
	/// <remarks>
	/// A retried step sends the message again. A FIFO queue drops the repeat within its deduplication window; the consumer of a standard queue has
	/// to accept the same message id twice.
	/// </remarks>
	[Step(Name = "Sqs/Send", Version = "V1", Label = "Send an SQS message",
		Description = "Sends a message to an Amazon SQS queue and waits for the message id of the service.", ConnectionsMarked = true)]
	Task<SqsSendResultV1> SendV1Async(SqsSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
