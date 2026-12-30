// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Tests an <c>sqs</c> connection by asking the service for its queues, without sending a message.</summary>
/// <param name="connector">Makes the client.</param>
/// <param name="options">The unkeyed options, which say whether plain text is allowed: there is one tester for every service key.</param>
/// <param name="clock">Measures the time.</param>
internal sealed class SqsConnectionTester(SqsConnector connector, IOptionsMonitor<SqsStepOptions> options, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc/>
	public string Type => SqsConnector.TYPE;

	/// <summary>Gets what makes the clients.</summary>
	public SqsConnector Connector { get; } = connector;

	/// <summary>Gets the unkeyed options.</summary>
	public IOptionsMonitor<SqsStepOptions> Options { get; } = options;

	/// <summary>Gets what measures the time.</summary>
	public TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
