// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Runs the steps of <see cref="ITeamsSteps"/>.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the service sent.</param>
/// <param name="clock">Reads the time that a delay given as a date is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed class TeamsSteps(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger<TeamsSteps>? logger = null,
	IMeterFactory? meterFactory = null) : ITeamsSteps
{
	internal IConnectionSource Source { get; } = source;

	internal IConnectionHttpClientProvider Clients { get; } = clients;

	internal IConnectionRedactor Redactor { get; } = redactor;

	internal TimeProvider Clock { get; } = clock;

	internal ILogger<TeamsSteps>? Logger { get; } = logger;

	internal IMeterFactory? MeterFactory { get; } = meterFactory;

	/// <inheritdoc />
	public Task<TeamsPostMessageResultV1> PostMessageV1Async(
		TeamsPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<TeamsUpdateMessageResultV1> UpdateMessageV1Async(
		TeamsUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<TeamsPostWebhookCardResultV1> PostWebhookCardV1Async(
		TeamsPostWebhookCardRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
