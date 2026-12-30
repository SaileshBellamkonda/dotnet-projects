// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Tests a <c>kafka</c> connection the way the produce step opens it.</summary>
/// <param name="connector">Opens the link.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the cluster.</remarks>
internal sealed class KafkaConnectionTester(KafkaConnector connector, IOptionsMonitor<KafkaStepOptions> options, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc/>
	public string Type => KafkaConnector.TYPE;

	/// <summary>Gets what opens the link.</summary>
	public KafkaConnector Connector { get; } = connector;

	/// <summary>Gets the unkeyed options.</summary>
	public IOptionsMonitor<KafkaStepOptions> Options { get; } = options;

	/// <summary>Gets what measures the time.</summary>
	public TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
