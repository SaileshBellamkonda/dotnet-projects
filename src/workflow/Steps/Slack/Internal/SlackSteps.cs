// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Runs the steps of <see cref="ISlackSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Slack sent.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed class SlackSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	ILogger<SlackSteps>? logger,
	IMeterFactory? meterFactory) : ISlackSteps
{
	internal IConnectionSource Source { get; } = source;

	internal IConnectionHttpClientProvider Clients { get; } = clients;

	internal IConnectionRedactor Redactor { get; } = redactor;

	internal ILogger<SlackSteps>? Logger { get; } = logger;

	internal IMeterFactory? MeterFactory { get; } = meterFactory;

	/// <inheritdoc />
	public Task<SlackPostMessageResultV1> PostMessageV1Async(
		SlackPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<SlackUpdateMessageResultV1> UpdateMessageV1Async(
		SlackUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<SlackFindUserResultV1> FindUserV1Async(
		SlackFindUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
