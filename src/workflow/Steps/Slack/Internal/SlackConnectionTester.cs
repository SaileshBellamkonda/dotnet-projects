// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Tests a Slack connection by asking Slack who the token belongs to.</summary>
/// <param name="clients">Gives the client of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
internal sealed class SlackConnectionTester(IConnectionHttpClientProvider clients, TimeProvider clock) : IConnectionTester
{
	internal IConnectionHttpClientProvider Clients { get; } = clients;

	internal TimeProvider Clock { get; } = clock;

	/// <inheritdoc />
	public string Type => SlackConnectionType.NAME;

	/// <inheritdoc />
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
