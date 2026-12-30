// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>The implementation of <see cref="IServiceBusSteps"/> over a connection of type <c>servicebus</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service says.</param>
/// <param name="connector">Holds the shared link of each connection.</param>
/// <param name="options">The allowed destinations of this registration.</param>
/// <param name="logger">Receives the failures.</param>
internal sealed class ServiceBusSteps(
	IConnectionSource connections, IConnectionRedactor redactor, ServiceBusConnector connector, ServiceBusStepOptions options,
	ILogger<ServiceBusSteps>? logger) : IServiceBusSteps
{
	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets what holds the links.</summary>
	public ServiceBusConnector Connector { get; } = connector;

	/// <summary>Gets the allowed destinations.</summary>
	public ServiceBusStepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<ServiceBusSteps>? Logger { get; } = logger;

	/// <inheritdoc/>
	public Task<ServiceBusSendResultV1> SendV1Async(
		ServiceBusSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
