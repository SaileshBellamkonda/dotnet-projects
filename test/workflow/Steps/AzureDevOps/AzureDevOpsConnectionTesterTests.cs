// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers the test of an <c>azuredevops</c> connection, which reads <c>_apis/connectionData</c>: any credential of the organization may. The
/// connection type is guarded, so the connection names <c>Connections/Test</c> in <c>AllowedSteps</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsConnectionTesterTests
{
	[Fact]
	public async Task AValidToken_Succeeds()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", "{}"));
		using AzureDevOpsConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.True(result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal("GET /_apis/connectionData?api-version=7.1-preview HTTP/1.1", Assert.Single(server.Requests));
	}

	// Azure DevOps answers a token that it does not take with its sign-in page under a successful status.
	[Theory]
	[InlineData("203 Non-Authoritative Information", ConnectionFailureReason.Unauthorized)]
	[InlineData("401 Unauthorized", ConnectionFailureReason.Unauthorized)]
	[InlineData("403 Forbidden", ConnectionFailureReason.Unauthorized)]
	[InlineData("404 Not Found", ConnectionFailureReason.Rejected)]
	[InlineData("500 Internal Server Error", ConnectionFailureReason.Rejected)]
	public async Task ARefusal_IsSentOnceAndNamed(string status, ConnectionFailureReason reason)
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply(status, "{}"));
		using AzureDevOpsConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(reason, result.Reason);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task TestPath_NamesAnotherPath()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", "{}"));
		using AzureDevOpsConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "_apis/projects"));

		await TestAsync(host).ConfigureAwait(true);

		Assert.Equal("GET /_apis/projects?api-version=7.1 HTTP/1.1", Assert.Single(server.Requests));
	}

	[Fact]
	public async Task ATestPathThatLeavesTheBaseAddress_IsRefusedWithoutARequest()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", "{}"));
		using AzureDevOpsConnectionHost host = new(server.Address, ("AllowedSteps:0", "Connections/Test"), ("TestPath", "../_apis/projects"));

		ConnectionTestResult result = await TestAsync(host).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, result.Reason);
		Assert.Empty(server.Requests);
	}

	private static async Task<ConnectionTestResult> TestAsync(AzureDevOpsConnectionHost host)
	{
		ConnectionDefinition? connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("azuredevops", AzureDevOpsConnectionHost.Cancel).ConfigureAwait(true);
		IConnectionTester tester = Assert.Single(host.Services.GetServices<IConnectionTester>(), static tester => tester.Type == "azuredevops");
		return await tester.TestAsync(connection!, AzureDevOpsConnectionHost.Cancel).ConfigureAwait(true);
	}
}
