// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers the test of a <c>github</c> connection, which reads <c>rate_limit</c>: GitHub lets every kind of token read it and does not count it. The
/// connection type is guarded, so the connection names <c>Connections/Test</c> in <c>AllowedSteps</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubConnectionTesterTests
{
	[Fact]
	public async Task AValidToken_Succeeds()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", "{}"));
		using GitHubConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal("GET /rate_limit HTTP/1.1", Assert.Single(server.Requests));
	}

	[Theory]
	[InlineData("401 Unauthorized", ConnectionFailureReason.Unauthorized)]
	[InlineData("403 Forbidden", ConnectionFailureReason.Unauthorized)]
	[InlineData("500 Internal Server Error", ConnectionFailureReason.Rejected)]
	public async Task ARefusal_IsSentOnceAndNamed(string status, ConnectionFailureReason reason)
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, "{}"));
		using GitHubConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(reason, result.Reason);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task TestPath_NamesAnotherPath()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", "{}"));
		using GitHubConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "meta"));

		await TestAsync(host).ConfigureAwait(true);

		Assert.Equal("GET /meta HTTP/1.1", Assert.Single(server.Requests));
	}

	[Fact]
	public async Task AnApiVersionThatIsNoDate_IsRefusedWithoutARequest()
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply("200 OK", "{}"));
		using GitHubConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("ApiVersion", "latest"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.Empty(server.Requests);
	}

	private static async Task<ConnectionTestResult> TestAsync(GitHubConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("github", GitHubConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "github");
		return await tester.TestAsync(connection!, GitHubConnectionHost.Cancel).ConfigureAwait(true);
	}
}
