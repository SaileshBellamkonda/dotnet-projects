// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>The implementation of <see cref="ISqsSteps"/> over a connection of type <c>sqs</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service says.</param>
/// <param name="connector">Makes the client of a connection.</param>
/// <param name="options">The allowed queues of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class SqsSteps(
	IConnectionSource connections, IConnectionRedactor redactor, SqsConnector connector, SqsStepOptions options,
	ILogger<SqsSteps>? logger, IMeterFactory? meterFactory) : ISqsSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.sqs.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.sqs.failures");

	private static readonly TimeSpan _maxDelay = TimeSpan.FromMinutes(15);

	/// <inheritdoc/>
	public async Task<SqsSendResultV1> SendV1Async(
		SqsSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		TagList tags = new() { { "step.name", context?.StepName } };
		_runs.Add(1, tags);
		List<string> secretForms = [];
		ConnectionDefinition? connection = null;
		try
		{
			Check(request);
			connection = await connections.GetForStepAsync(request.Connection, context?.StepName, cancellationToken).ConfigureAwait(false);
			using ISqsLink link = await connector.OpenAsync(connection, options.AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			SqsSendResultV1 sent = await link.SendAsync(request, cancellationToken).ConfigureAwait(false);

			// The ids are text of the service, which can repeat what it was sent
			Task<string> RedactedAsync(string text) => SqsFailure.RedactAsync(text, redactor, connection, secretForms);

			return sent with
			{
				ServiceMessageId = await RedactedAsync(sent.ServiceMessageId).ConfigureAwait(false),
				SequenceNumber = sent.SequenceNumber is null ? null : await RedactedAsync(sent.SequenceNumber).ConfigureAwait(false),
			};
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not StepFailureException)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await SqsFailure.CreateAsync(
				exception, redactor, connection, $"SQS send on the connection '{request.Connection}' failed", secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	// What can be refused without a connection
	private void Check(SqsSendRequestV1 request)
	{
		if (string.IsNullOrWhiteSpace(request.Connection) || string.IsNullOrWhiteSpace(request.Queue)
			|| string.IsNullOrWhiteSpace(request.MessageId) || string.IsNullOrEmpty(request.Body))
		{
			throw Refused("A send needs a Connection, a Queue, a Body and a MessageId.");
		}

		// An address or a path in place of a name could reach a queue that the list was not asked about
		if (!SqsQueueNames.IsName(request.Queue))
		{
			throw Refused("The Queue is the name of a queue: up to 80 letters, digits, '-' and '_', ending in '.fifo' for a FIFO queue.");
		}

		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(request.Queue))
		{
			throw Refused($"The queue '{request.Queue}' is not listed in SqsStepOptions.AllowedDestinations.");
		}

		bool fifo = request.Queue.EndsWith(SqsQueueNames.FIFO_SUFFIX, StringComparison.Ordinal);
		if (fifo && string.IsNullOrWhiteSpace(request.GroupId))
		{
			throw Refused("A send to a FIFO queue needs a GroupId.");
		}

		if (request.Delay is { } delay && (delay < TimeSpan.Zero || delay > _maxDelay || (fifo && delay > TimeSpan.Zero)))
		{
			throw Refused("The Delay is from 0 to 15 minutes, and a FIFO queue takes none for one message.");
		}

		if (request.Attributes?.Any(static attribute => attribute.Value is null) == true)
		{
			throw Refused("An attribute of a message needs a value.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
}
