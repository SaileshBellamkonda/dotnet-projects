// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>The implementation of <see cref="IKafkaSteps"/> over a connection of type <c>kafka</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the cluster says.</param>
/// <param name="connector">Holds the shared link of each connection.</param>
/// <param name="options">The allowed topics of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class KafkaSteps(
	IConnectionSource connections, IConnectionRedactor redactor, KafkaConnector connector, KafkaStepOptions options,
	ILogger<KafkaSteps>? logger, IMeterFactory? meterFactory) : IKafkaSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.kafka.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.kafka.failures");

	/// <inheritdoc/>
	public async Task<KafkaProduceResultV1> ProduceV1Async(
		KafkaProduceRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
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
			IKafkaLink link = await connector.GetSharedAsync(connection, options.AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			return await link.ProduceAsync(request, cancellationToken).ConfigureAwait(false);
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not StepFailureException)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await KafkaFailure.CreateAsync(
				exception, redactor, connection, $"Kafka produce on the connection '{request.Connection}' failed", secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	// What can be refused without a connection
	private void Check(KafkaProduceRequestV1 request)
	{
		if (string.IsNullOrWhiteSpace(request.Connection) || string.IsNullOrWhiteSpace(request.Topic)
			|| string.IsNullOrWhiteSpace(request.MessageId) || request.Value is null)
		{
			throw Refused("A produce needs a Connection, a Topic, a Value and a MessageId; the Value can be empty text.");
		}

		if (request.Headers?.Any(static header => header.Value is null) == true)
		{
			throw Refused("A header of a record needs a value, which can be empty text.");
		}

		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(request.Topic))
		{
			throw Refused($"The topic '{request.Topic}' is not listed in KafkaStepOptions.AllowedDestinations.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
}
