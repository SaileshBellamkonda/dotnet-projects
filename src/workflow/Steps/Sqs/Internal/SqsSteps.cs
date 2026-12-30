// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>The implementation of <see cref="ISqsSteps"/> over a connection of type <c>sqs</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service says.</param>
/// <param name="connector">Makes the client of a connection.</param>
/// <param name="options">The allowed queues of this registration.</param>
/// <param name="logger">Receives the failures.</param>
/// <param name="meterFactory">The meter factory of the host.</param>
internal sealed class SqsSteps(
	IConnectionSource connections, IConnectionRedactor redactor, SqsConnector connector, SqsStepOptions options,
	ILogger<SqsSteps>? logger, IMeterFactory? meterFactory) : ISqsSteps
{
	/// <summary>Gets what looks up connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets what makes the clients.</summary>
	public SqsConnector Connector { get; } = connector;

	/// <summary>Gets the allowed queues.</summary>
	public SqsStepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<SqsSteps>? Logger { get; } = logger;

	/// <summary>Gets the meter factory of the host.</summary>
	public IMeterFactory? MeterFactory { get; } = meterFactory;

	/// <inheritdoc/>
	public Task<SqsSendResultV1> SendV1Async(
		SqsSendRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
