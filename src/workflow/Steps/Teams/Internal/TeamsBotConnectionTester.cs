// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Tests a bot connection by getting an access token with its client credentials, which posts nothing.</summary>
/// <param name="tokens">Gets the access token of the connection.</param>
/// <param name="clock">Measures how long the test takes.</param>
internal sealed class TeamsBotConnectionTester(IConnectionAccessTokenProvider tokens, TimeProvider clock) : IConnectionTester
{
	internal IConnectionAccessTokenProvider Tokens { get; } = tokens;

	internal TimeProvider Clock { get; } = clock;

	/// <inheritdoc />
	public string Type => TeamsConnectionTypes.BOT;

	/// <inheritdoc />
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
