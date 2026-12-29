// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers the test of a <c>gitlab</c> connection, which reads <c>user</c>: personal, project and group tokens may. The
/// connection type is guarded, so the connection names <c>Connections/Test</c> in <c>AllowedSteps</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabConnectionTesterTests
{
	[Fact]
	public async Task AValidToken_Succeeds()
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", "{}"));
		using GitLabConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal("GET /user HTTP/1.1", Assert.Single(server.Requests));
	}

	[Theory]
	[InlineData("401 Unauthorized", ConnectionFailureReason.Unauthorized)]
	[InlineData("403 Forbidden", ConnectionFailureReason.Unauthorized)]
	[InlineData("500 Internal Server Error", ConnectionFailureReason.Rejected)]
	public async Task ARefusal_IsSentOnceAndNamed(string status, ConnectionFailureReason reason)
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply(status, "{}"));
		using GitLabConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(reason, result.Reason);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task TestPath_NamesAnotherPath()
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", "{}"));
		using GitLabConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "metadata"));

		await TestAsync(host).ConfigureAwait(true);

		Assert.Equal("GET /metadata HTTP/1.1", Assert.Single(server.Requests));
	}

	[Fact]
	public async Task ATestPathThatLeavesTheBaseAddress_IsRefusedWithoutARequest()
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", "{}"));
		using GitLabConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "../user"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.Empty(server.Requests);
	}

	private static async Task<ConnectionTestResult> TestAsync(GitLabConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("gitlab", GitLabConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "gitlab");
		return await tester.TestAsync(connection!, GitLabConnectionHost.Cancel).ConfigureAwait(true);
	}
}
