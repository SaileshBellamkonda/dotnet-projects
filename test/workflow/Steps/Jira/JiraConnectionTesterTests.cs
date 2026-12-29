// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers the test of a <c>jira</c> connection, which reads <c>rest/api/3/myself</c>, the user that the connection is. The connection type is
/// guarded, so the connection names <c>Connections/Test</c> in <c>AllowedSteps</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraConnectionTesterTests
{
	[Fact]
	public async Task AValidToken_Succeeds()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", "{}"));
		using JiraConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal("GET /rest/api/3/myself HTTP/1.1", Assert.Single(server.Requests));
	}

	[Theory]
	[InlineData("401 Unauthorized", "X-Other: 1", ConnectionFailureReason.Unauthorized)]
	[InlineData("403 Forbidden", "X-Other: 1", ConnectionFailureReason.Unauthorized)]
	[InlineData("200 OK", "X-Seraph-LoginReason: AUTHENTICATED_FAILED", ConnectionFailureReason.Unauthorized)]
	[InlineData("404 Not Found", "X-Other: 1", ConnectionFailureReason.Rejected)]
	[InlineData("500 Internal Server Error", "X-Other: 1", ConnectionFailureReason.Rejected)]
	public async Task ARefusal_IsSentOnceAndNamed(string status, string header, ConnectionFailureReason reason)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(status, "{}", header));
		using JiraConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(reason, result.Reason);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task TestPath_NamesAnotherPath()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", "{}"));
		using JiraConnectionHost host = new(
			server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "rest/servicedeskapi/info"));

		await TestAsync(host).ConfigureAwait(true);

		Assert.Equal("GET /rest/servicedeskapi/info HTTP/1.1", Assert.Single(server.Requests));
	}

	[Fact]
	public async Task ATestPathThatLeavesTheBaseAddress_IsRefusedWithoutARequest()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", "{}"));
		using JiraConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "../rest/api/3/myself"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.Empty(server.Requests);
	}

	private static async Task<ConnectionTestResult> TestAsync(JiraConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("jira", JiraConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "jira");
		return await tester.TestAsync(connection!, JiraConnectionHost.Cancel).ConfigureAwait(true);
	}
}
