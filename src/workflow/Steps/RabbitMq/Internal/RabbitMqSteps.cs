// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>The implementation of <see cref="IRabbitMqSteps"/> over a connection of type <c>rabbitmq</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the broker says.</param>
/// <param name="connector">Opens the link.</param>
/// <param name="options">The allowed destinations of this registration.</param>
/// <param name="logger">Receives the failures.</param>
internal sealed class RabbitMqSteps(
	IConnectionSource connections, IConnectionRedactor redactor, RabbitMqConnector connector, RabbitMqStepOptions options,
	ILogger<RabbitMqSteps>? logger) : IRabbitMqSteps
{
	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets what opens the link.</summary>
	public RabbitMqConnector Connector { get; } = connector;

	/// <summary>Gets the allowed destinations.</summary>
	public RabbitMqStepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<RabbitMqSteps>? Logger { get; } = logger;

	/// <inheritdoc/>
	public Task<RabbitMqPublishResultV1> PublishAsync(RabbitMqPublishRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
