// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>The implementation of <see cref="IRabbitMqSteps"/> over a connection of type <c>rabbitmq</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the broker says.</param>
/// <param name="connector">Holds the shared link of each connection.</param>
/// <param name="options">The allowed destinations of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class RabbitMqSteps(
	IConnectionSource connections, IConnectionRedactor redactor, RabbitMqConnector connector, RabbitMqStepOptions options,
	ILogger<RabbitMqSteps>? logger, IMeterFactory? meterFactory) : IRabbitMqSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.rabbitmq.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.rabbitmq.failures");

	/// <inheritdoc/>
	public async Task<RabbitMqPublishResultV1> PublishV1Async(
		RabbitMqPublishRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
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
			IRabbitMqLink link = await connector.GetSharedAsync(connection, options.AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			await link.PublishAsync(request, cancellationToken).ConfigureAwait(false);
			return new RabbitMqPublishResultV1(request.Exchange, request.RoutingKey, request.MessageId);
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not StepFailureException)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await RabbitMqFailure.CreateAsync(
				exception, redactor, connection, $"RabbitMq publish on the connection '{request.Connection}' failed", secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	// What can be refused without a connection
	private void Check(RabbitMqPublishRequestV1 request)
	{
		if (string.IsNullOrWhiteSpace(request.Connection) || string.IsNullOrWhiteSpace(request.MessageId))
		{
			throw Refused("A publish needs a Connection and a MessageId.");
		}

		if (request.Exchange is null || request.RoutingKey is null || request.Body is null)
		{
			throw Refused("A publish needs an Exchange, a RoutingKey and a Body; each of them can be empty text.");
		}

		if (request.Exchange.Length == 0 && request.RoutingKey.Length == 0)
		{
			throw Refused("A publish to the default exchange names the queue in RoutingKey.");
		}

		// With a slash, one exchange would read as another one and a longer routing key in the allow list
		if (request.Exchange.Contains('/', StringComparison.Ordinal))
		{
			throw Refused("An exchange whose name holds '/' cannot be published to.");
		}

		string destination = $"{request.Exchange}/{request.RoutingKey}";
		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(destination))
		{
			throw Refused($"The destination '{destination}' is not listed in RabbitMqStepOptions.AllowedDestinations.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
}
