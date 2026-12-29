// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Tests a <c>rabbitmq</c> connection by opening it, the way the publish step does.</summary>
/// <param name="connector">Opens the link.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the broker.</remarks>
internal sealed class RabbitMqConnectionTester(RabbitMqConnector connector, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc/>
	public string Type => RabbitMqConnector.TYPE;

	/// <summary>Gets what opens the link.</summary>
	public RabbitMqConnector Connector { get; } = connector;

	/// <summary>Gets what measures the time.</summary>
	public TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken) => throw new NotImplementedException();
}
