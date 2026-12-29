// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers the test of a bot connection, which gets a token and posts nothing.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsConnectionTesterTests
{
	[Fact]
	public async Task ABotWhoseClientIsAccepted_PassesAndPostsNothing()
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply("200 OK", TeamsReplies.Token(TeamsConnectionHost.ACCESS_TOKEN)));
		using TeamsConnectionHost host = new(server.Address);

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.None, result.Reason);
		Assert.Equal("POST /api/token HTTP/1.1", Assert.Single(server.Requests));
	}

	[Theory]
	[InlineData("400 Bad Request")]
	[InlineData("401 Unauthorized")]
	public async Task ABotWhoseClientIsRefused_IsUnauthorized(string status)
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply(status, """{"error":"invalid_client"}"""));
		using TeamsConnectionHost host = new(server.Address);

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.Unauthorized, result.Reason);
	}

	[Fact]
	public async Task ABotWithoutClientCredentials_Fails()
	{
		using TeamsStepsServer server = new(TeamsStepsServer.Reply("200 OK", "{}"));
		using TeamsConnectionHost host = new(server.Address, ("Connections:bot:Auth:Kind", "Bearer"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.Empty(server.Requests);
	}

	private static async Task<ConnectionTestResult> TestAsync(TeamsConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("bot", TeamsConnectionHost.Cancel).ConfigureAwait(false);
		Assert.NotNull(connection);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "teamsbot");
		return await tester.TestAsync(connection, TeamsConnectionHost.Cancel).ConfigureAwait(false);
	}
}
