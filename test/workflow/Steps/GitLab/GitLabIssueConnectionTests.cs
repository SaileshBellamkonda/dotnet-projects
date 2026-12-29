// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The issue steps over the real connection services: who the connection is, what is not sent again, and what is redacted.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabIssueConnectionTests
{
	private static string Me => GitLabStepsServer.Reply("200 OK", GitLabItems.Me);

	private static string None => GitLabStepsServer.Reply("200 OK", "[]");

	private static string Created => GitLabStepsServer.Reply("201 Created", GitLabItems.Issue(6).ToJsonString());

	[Fact]
	public async Task TheUser_IsAskedForOnceForTheSettingsOfAConnection()
	{
		using GitLabStepsServer server = new(Me, None, Created, None, Created, Me, None, Created);
		using GitLabConnectionHost host = new(server.Address);

		await CreateAsync(host).ConfigureAwait(true);
		await CreateAsync(host).ConfigureAwait(true);
		Assert.Single(server.Requests, static request => request.StartsWith("GET /user ", StringComparison.Ordinal));

		// Another token may be another user
		host.Configuration["Keys:other"] = "another-token";
		host.Configuration["Connections:gitlab:Auth:Token"] = "secret:config:Keys:other";
		((Microsoft.Extensions.Configuration.IConfigurationRoot)host.Configuration).Reload();
		await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal(2, server.Requests.Count(static request => request.StartsWith("GET /user ", StringComparison.Ordinal)));
	}

	// A write is not repeated after a server error, with or without a key.
	[Fact]
	public async Task ACreateAnsweredWithAServerError_IsSentOnce()
	{
		using GitLabStepsServer server = new(Me, None, GitLabStepsServer.Reply("502 Bad Gateway", string.Empty), Created);
		using GitLabConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host)).ConfigureAwait(true);

		Assert.Equal(3, server.Requests.Count);
	}

	[Fact]
	public async Task ASecretInAnIssue_IsRedactedInTheResult()
	{
		const string TOKEN = GitLabConnectionHost.TOKEN;
		JsonObject issue = GitLabItems.Issue(1, $"text {TOKEN}");
		issue["title"] = $"title {TOKEN}";
		issue["web_url"] = $"https://gitlab.com/{TOKEN}";
		issue["state"] = TOKEN;
		issue["labels"] = new JsonArray(TOKEN);
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", issue.ToJsonString(), $"X-Echo: {TOKEN}"));
		using GitLabConnectionHost host = new(server.Address);

		GitLabGetIssueResultV1 result = await host.Services.GetRequiredService<IGitLabSteps>().GetIssueV1Async(
			new("gitlab", "42", 1), GitLabStubHost.Context("GitLab/GetIssue"), GitLabConnectionHost.Cancel).ConfigureAwait(true);

		Assert.DoesNotContain(TOKEN, JsonSerializer.Serialize(result), StringComparison.Ordinal);
		Assert.Equal("title [redacted]", result.Title);
		Assert.Equal(["[redacted]"], result.Labels);
		Assert.DoesNotContain(host.Logs, static entry => entry.Contains(TOKEN, StringComparison.Ordinal));
	}

	private static Task<GitLabCreateIssueResultV1> CreateAsync(GitLabConnectionHost host)
		=> host.Services.GetRequiredService<IGitLabSteps>().CreateIssueV1Async(
			new("gitlab", "42", "Found a bug", IdempotencyKey: GitLabItems.KEY),
			GitLabStubHost.Context("GitLab/CreateIssue"), GitLabConnectionHost.Cancel);
}
