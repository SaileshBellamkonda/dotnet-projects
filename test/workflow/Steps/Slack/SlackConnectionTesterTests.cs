// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// Covers the test of a <c>slack</c> connection, which asks <c>auth.test</c>. The connection type is guarded, so the connection names
/// <c>Connections/Test</c> in <c>AllowedSteps</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackConnectionTesterTests
{
	[Fact]
	public async Task AValidToken_Succeeds()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.AUTHENTICATED));
		using SlackConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Contains("/api/auth.test ", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	// Slack answers a bad token with status 200.
	[Fact]
	public async Task ARefusedToken_IsUnauthorized()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.Refused("invalid_auth")));
		using SlackConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.Unauthorized, result.Reason);
	}

	private static async Task<ConnectionTestResult> TestAsync(SlackConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("slack", SlackConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "slack");
		return await tester.TestAsync(connection!, SlackConnectionHost.Cancel).ConfigureAwait(true);
	}
}
