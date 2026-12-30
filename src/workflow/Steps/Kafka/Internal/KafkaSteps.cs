// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>The implementation of <see cref="IKafkaSteps"/> over a connection of type <c>kafka</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the cluster says.</param>
/// <param name="connector">Holds the shared link of each connection.</param>
/// <param name="options">The allowed topics of this registration.</param>
/// <param name="logger">Receives the failures.</param>
internal sealed class KafkaSteps(
	IConnectionSource connections, IConnectionRedactor redactor, KafkaConnector connector, KafkaStepOptions options,
	ILogger<KafkaSteps>? logger) : IKafkaSteps
{
	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets what holds the links.</summary>
	public KafkaConnector Connector { get; } = connector;

	/// <summary>Gets the allowed topics.</summary>
	public KafkaStepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<KafkaSteps>? Logger { get; } = logger;

	/// <inheritdoc/>
	public Task<KafkaProduceResultV1> ProduceV1Async(
		KafkaProduceRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
