// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers <c>GitLab/RunPipeline</c> over <c>/projects/{id}/pipeline</c>, which takes variables as a list of <c>key</c> and <c>value</c>, and
/// <c>GetPipeline</c> over <c>/projects/{id}/pipelines/{pipeline}</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabPipelineStepTests
{
	private const string PROJECT = "https://gitlab.com/api/v4/projects/group%2Fproject/";

	private const string PIPELINE =
		"""{"id":17000000001,"iid":3,"status":"pending","web_url":"https://gitlab.com/group/project/-/pipelines/17000000001"}""";

	[Fact]
	public async Task ARun_GivesThePipelineThatWasStarted()
	{
		using GitLabStubHost host = new(new StubReply(PIPELINE, HttpStatusCode.Created));

		GitLabRunPipelineResultV1 result = await RunAsync(
			host, new("gitlab", "group/project", "main", new Dictionary<string, string> { ["Target_Name"] = "prod" })).ConfigureAwait(true);

		Assert.Equal((17_000_000_001L, "https://gitlab.com/group/project/-/pipelines/17000000001", "pending"),
			(result.PipelineId, result.Url, result.Status));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(PROJECT + "pipeline", sent.Address.AbsoluteUri);
		Assert.Equal("""{"ref":"main","variables":[{"key":"Target_Name","value":"prod"}]}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task ARunWithoutVariables_SendsTheRefOnly()
	{
		using GitLabStubHost host = new(new StubReply(PIPELINE, HttpStatusCode.Created));

		await RunAsync(host, new("gitlab", "group/project", "v1")).ConfigureAwait(true);

		Assert.Equal("""{"ref":"v1"}""", Assert.Single(host.Sent).Body);
	}

	[Theory]
	[InlineData("group/project", " ")]
	[InlineData("..", "main")]
	public async Task AnUnusableRun_FailsWithoutARequest(string project, string reference)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(host, new("gitlab", project, reference))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A run is at least once: it is not sent again after a server error, which may have started the pipeline.
	[Fact]
	public async Task ARunAnsweredWithAServerError_IsSentOnce()
	{
		using GitLabStepsServer server = new(
			GitLabStepsServer.Reply("500 Internal Server Error", string.Empty), GitLabStepsServer.Reply("201 Created", PIPELINE));
		using GitLabConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Services.GetRequiredService<IGitLabSteps>().RunPipelineV1Async(
			new("gitlab", "42", "main"), GitLabStubHost.Context("GitLab/RunPipeline"), GitLabConnectionHost.Cancel)).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APipeline_IsReadOnce()
	{
		using GitLabStubHost host = new(new StubReply(PIPELINE));

		GitLabGetPipelineResultV1 result = await ReadAsync(host, 17_000_000_001L).ConfigureAwait(true);

		Assert.Equal((17_000_000_001L, "pending"), (result.PipelineId, result.Status));
		Assert.Equal(PROJECT + "pipelines/17000000001", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("""{"id":5,"web_url":"https://gitlab.com/g/p/-/pipelines/5"}""")]
	[InlineData("""{"status":"success","web_url":"https://gitlab.com/g/p/-/pipelines/5"}""")]
	[InlineData("""{"id":5,"status":"success"}""")]
	public async Task APipelineWithoutIdAddressOrStatus_Fails(string body)
	{
		using GitLabStubHost host = new(new StubReply(body));

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 5)).ConfigureAwait(true);
	}

	[Fact]
	public async Task APipelineIdThatIsNotAboveZero_FailsWithoutARequest()
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 0)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<GitLabRunPipelineResultV1> RunAsync(GitLabStubHost host, GitLabRunPipelineRequestV1 request)
		=> host.Steps.RunPipelineV1Async(request, GitLabStubHost.Context("GitLab/RunPipeline"), GitLabStubHost.Cancel);

	private static Task<GitLabGetPipelineResultV1> ReadAsync(GitLabStubHost host, long pipeline)
		=> host.Steps.GetPipelineV1Async(
			new("gitlab", "group/project", pipeline), GitLabStubHost.Context("GitLab/GetPipeline"), GitLabStubHost.Cancel);
}
