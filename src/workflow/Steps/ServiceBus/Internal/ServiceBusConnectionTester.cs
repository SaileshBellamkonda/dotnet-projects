// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Tests a <c>servicebus</c> connection the way the send step opens it.</summary>
/// <param name="connector">Opens the link.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the service.</remarks>
internal sealed class ServiceBusConnectionTester(ServiceBusConnector connector, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc/>
	public string Type => ServiceBusConnector.TYPE;

	/// <summary>Gets what opens the link.</summary>
	public ServiceBusConnector Connector { get; } = connector;

	/// <summary>Gets what measures the time.</summary>
	public TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
