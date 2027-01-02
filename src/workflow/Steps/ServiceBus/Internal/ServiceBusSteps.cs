// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>The implementation of <see cref="IServiceBusSteps"/> over a connection of type <c>servicebus</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service says.</param>
/// <param name="connector">Holds the shared link of each connection.</param>
/// <param name="options">The allowed destinations of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class ServiceBusSteps(
	IConnectionSource connections, IConnectionRedactor redactor, ServiceBusConnector connector, ServiceBusStepOptions options,
	ILogger<ServiceBusSteps>? logger, IMeterFactory? meterFactory) : IServiceBusSteps
{
	private readonly Counter<long> _runs = MeterOf(meterFactory).CreateCounter<long>("step.servicebus.runs");
	private readonly Counter<long> _failures = MeterOf(meterFactory).CreateCounter<long>("step.servicebus.failures");

	/// <inheritdoc/>
	public async Task<ServiceBusSendResultV1> SendV1Async(
		ServiceBusSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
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
			IServiceBusLink link = await connector.GetSharedAsync(connection, options.AllowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
			await link.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return new ServiceBusSendResultV1(request.Destination, request.MessageId);
		}
		// A cancellation reaches the dispatcher as one, whatever the library made of it
		catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is not StepFailureException)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception)
		{
			_failures.Add(1, tags);
			StepFailureException failure = await ServiceBusFailure.CreateAsync(
				exception, redactor, connection, $"ServiceBus send on the connection '{request.Connection}' failed", secretForms).ConfigureAwait(false);
			logger?.LogException(failure.Message, failure);
			throw failure;
		}
	}

	// What can be refused without a connection
	private void Check(ServiceBusSendRequestV1 request)
	{
		if (string.IsNullOrWhiteSpace(request.Connection) || string.IsNullOrWhiteSpace(request.Destination)
			|| string.IsNullOrWhiteSpace(request.MessageId) || request.Body is null)
		{
			throw Refused("A send needs a Connection, a Destination, a Body and a MessageId; the Body can be empty text.");
		}

		if (!new DestinationAllowList(options.AllowedDestinations).IsAllowed(request.Destination))
		{
			throw Refused($"The destination '{request.Destination}' is not listed in ServiceBusStepOptions.AllowedDestinations.");
		}
	}

	private static StepFailureException Refused(string message) => new(message, failureDetails: null);

	// The factory of the host hands out one meter for a name and a version
	private static Meter MeterOf(IMeterFactory? meterFactory)
		=> meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
}
