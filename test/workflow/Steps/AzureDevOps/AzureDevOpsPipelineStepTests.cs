// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/RunPipeline</c> and <c>GetPipelineRun</c> over the runs of a pipeline. A run takes its branch as the ref of the
/// repository <c>self</c>, template parameters as they are and variables with a value each.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsPipelineStepTests
{
	private const string RUNS = "https://dev.azure.com/fabrikam/web/_apis/pipelines/5/runs";

	private const string PAGE = "https://dev.azure.com/fabrikam/web/_build/results?buildId=9";

	// The end that every answer about the run shares, with the address of its page
	private const string LINKS = ""","pipeline":{"id":5},"_links":{"web":{"href":""" + "\"" + PAGE + "\"}}}";

	private const string RUNNING = """{"id":9,"state":"inProgress" """ + LINKS;

	private const string SUCCEEDED = """{"id":9,"state":"completed","result":"succeeded" """ + LINKS;

	[Fact]
	public async Task ARun_SendsItsBranchParametersAndVariables()
	{
		using AzureDevOpsStubHost host = new(new StubReply(RUNNING));

		AzureDevOpsRunPipelineResultV1 result = await RunAsync(
			host, new(
				"azuredevops", "web", 5, "main", new Dictionary<string, string> { ["Target"] = "test" },
				new Dictionary<string, string> { ["System.Debug"] = "true" }))
			.ConfigureAwait(true);

		Assert.Equal((5, 9, PAGE, "inProgress", null), (result.PipelineId, result.RunId, result.Url, result.State, result.Result));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(RUNS + "?api-version=7.1", sent.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal(
			"""{"resources":{"repositories":{"self":{"refName":"refs/heads/main"}}},"templateParameters":{"Target":"test"},"variables":{"System.Debug":{"value":"true"}}}""",
			sent.Body);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task ARunOfTheDefaultBranch_SendsNoMore(string? branch)
	{
		using AzureDevOpsStubHost host = new(new StubReply(RUNNING));

		await RunAsync(host, new("azuredevops", "web", 5, branch)).ConfigureAwait(true);

		Assert.Equal("{}", Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task ARefusedRun_IsSentOnce()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply("""{"message":"A variable cannot be set."}""", HttpStatusCode.BadRequest), new StubReply(RUNNING));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => RunAsync(host, new("azuredevops", "web", 5))).ConfigureAwait(true);

		Assert.Contains("A variable cannot be set.", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task AGet_ReadsTheRunOnce()
	{
		using AzureDevOpsStubHost host = new(new StubReply(SUCCEEDED));

		AzureDevOpsGetPipelineRunResultV1 result = await GetAsync(host, 5, 9).ConfigureAwait(true);

		Assert.Equal((5, 9, PAGE, "completed", "succeeded"), (result.PipelineId, result.RunId, result.Url, result.State, result.Result));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(RUNS + "/9?api-version=7.1", sent.Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("""{"id":9,"state":"inProgress"}""")]
	[InlineData("""{"id":9,"_links":{"web":{"href":"https://dev.azure.com/x"}}}""")]
	[InlineData("""{"state":"inProgress","_links":{"web":{"href":"https://dev.azure.com/x"}}}""")]
	public async Task AnAnswerWithoutTheRun_Fails(string body)
	{
		using AzureDevOpsStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, 5, 9)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0, 9)]
	[InlineData(5, 0)]
	public async Task AGetOfNoId_FailsWithoutARequest(long pipelineId, long runId)
	{
		using AzureDevOpsStubHost host = new(new StubReply(RUNNING));

		await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, pipelineId, runId)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData(0, "name")]
	[InlineData(5, " ")]
	public async Task AnUnusableRun_FailsWithoutARequest(long pipelineId, string variable)
	{
		using AzureDevOpsStubHost host = new(new StubReply(RUNNING));

		await Assert.ThrowsAsync<StepFailureException>(() => RunAsync(
			host, new("azuredevops", "web", pipelineId, Variables: new Dictionary<string, string> { [variable] = "x" })))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<AzureDevOpsRunPipelineResultV1> RunAsync(AzureDevOpsStubHost host, AzureDevOpsRunPipelineRequestV1 request)
		=> host.Steps.RunPipelineV1Async(request, AzureDevOpsStubHost.Context("AzureDevOps/RunPipeline"), AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsGetPipelineRunResultV1> GetAsync(AzureDevOpsStubHost host, long pipelineId, long runId)
		=> host.Steps.GetPipelineRunV1Async(
			new("azuredevops", "web", pipelineId, runId), AzureDevOpsStubHost.Context("AzureDevOps/GetPipelineRun"),
			AzureDevOpsStubHost.Cancel);
}
