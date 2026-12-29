// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers what <c>AzureDevOpsClient</c> sends and reads. Every request of the REST API names its version in <c>api-version</c>, a work item is
/// written as a JSON patch document, and a personal access token is sent as <c>Basic</c> with an empty user name.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsClientRequestTests
{
	private const string PATH = "web/_apis/git/pullrequests/22";

	[Fact]
	public async Task ARead_SendsTheHeadersAndTheVersionAndReadsTheBody()
	{
		using AzureDevOpsStubHost host = new();

		AzureDevOpsReply<PullRequestReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new PullRequestReply(22, "active", "Found a bug"), reply.Body);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(AzureDevOpsStubHost.BASE_ADDRESS + PATH + "?api-version=7.1", sent.Address.AbsoluteUri);
		Assert.Contains("Accept: application/json", sent.Headers, StringComparison.Ordinal);
		Assert.Contains("User-Agent: GoldBull.Workflow.Steps.AzureDevOps", sent.Headers, StringComparison.Ordinal);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("AzureDevOps/GetPullRequest", Assert.Single(host.ClientSteps));
	}

	[Theory]
	[InlineData("web/_apis/git/pullrequests?searchCriteria.status=active", "web/_apis/git/pullrequests?searchCriteria.status=active&api-version=7.1")]
	[InlineData("web/_apis/wit/workItems/1/comments?api-version=7.1-preview.4", "web/_apis/wit/workItems/1/comments?api-version=7.1-preview.4")]
	public async Task TheVersion_IsAddedToAQueryAndNotTwice(string path, string sent)
	{
		using AzureDevOpsStubHost host = new();

		await host.Client.GetAsync(AzureDevOpsReplies.Call(), path, AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(AzureDevOpsStubHost.BASE_ADDRESS + sent, Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	// A write is repeated by the connection only when Azure DevOps refuses it for its rate, and has no idempotency key that would allow more.
	[Fact]
	public async Task AWrite_SendsJsonAndAllowsARepeatForTheRateOnly()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.PULL_REQUEST, HttpStatusCode.Created));

		AzureDevOpsReply<PullRequestReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal(22, reply.Body?.PullRequestId);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal("""{"title":"Found a bug"}""", sent.Body);
		Assert.Equal("application/json", sent.ContentType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
	}

	[Fact]
	public async Task APatchDocument_IsSentAsOne()
	{
		using AzureDevOpsStubHost host = new();

		await host.Client.SendDocumentAsync(
			AzureDevOpsReplies.Call(), HttpMethod.Patch, "web/_apis/wit/workitems/7",
			[new AzureDevOpsPatchOperation("test", "/rev", AzureDevOpsReplies.Number(3))],
			AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel).ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Patch, sent.Method);
		Assert.Equal("""[{"op":"test","path":"/rev","value":3}]""", sent.Body);
		Assert.Equal("application/json-patch+json", sent.ContentType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task AWriteWithoutABodyInTheAnswer_GivesNoBody()
	{
		using AzureDevOpsStubHost host = new(new StubReply(string.Empty, HttpStatusCode.NoContent));

		AzureDevOpsReply<PullRequestReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Null(reply.Body);
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	[InlineData("<html>Bad gateway</html>")]
	public async Task AReadWithoutItsResult_Fails(string body)
	{
		using AzureDevOpsStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal("AzureDevOps/GetPullRequest through the connection 'azuredevops' got an answer without its result.", failure.Message);
	}

	[Fact]
	public async Task AStepThatTheConnectionDoesNotAdmit_IsNotSent()
	{
		using AzureDevOpsStubHost host = new() { AllowedSteps = ["AzureDevOps/GetFile"] };

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("Fabrikam", "Fabrikam")]
	[InlineData("Fabrikam Fiber", "Fabrikam%20Fiber")]
	[InlineData("web?api-version=1#x", "web%3Fapi-version%3D1%23x")]
	[InlineData("$Bug", "%24Bug")]
	public void AValue_IsOneSegmentOfThePath(string value, string segment)
		=> Assert.Equal(segment, AzureDevOpsPaths.Segment(value));

	// A name in Azure DevOps holds no slash, so a value with one can only be meant to reach another resource.
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("web/other")]
	[InlineData("web\\other")]
	public void AValueThatIsNotOneSegment_IsRefused(string value)
		=> Assert.ThrowsAny<ArgumentException>(() => AzureDevOpsPaths.Segment(value));

	[Fact]
	public async Task AnEscapedProject_ReachesTheServiceAsOneSegment()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.PULL_REQUEST));
		using AzureDevOpsConnectionHost host = new(server.Address, ("Limits:AllowedPathPrefixes:0", "Fabrikam%20Fiber"));

		await host.Client.GetAsync(
			AzureDevOpsReplies.Call(), AzureDevOpsPaths.Segment("Fabrikam Fiber") + "/_apis/git/pullrequests/22",
			AzureDevOpsReplies.PullRequest, AzureDevOpsConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal("GET /Fabrikam%20Fiber/_apis/git/pullrequests/22?api-version=7.1 HTTP/1.1", Assert.Single(server.Requests));
	}

	[Theory]
	[InlineData("web/../_apis/projects")]
	[InlineData("https://example.com/projects")]
	public async Task APathThatLeavesTheBaseAddress_IsNotSent(string path)
	{
		using AzureDevOpsStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Client.GetAsync(
			AzureDevOpsReplies.Call(), path, AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AToken_IsSentAsBasicWithAnEmptyUserName()
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.PULL_REQUEST));
		using AzureDevOpsConnectionHost host = new(server.Address);

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Contains("Authorization: Basic " + AzureDevOpsConnectionHost.BASIC, Assert.Single(server.Messages), StringComparison.Ordinal);
	}

	// A service principal of Entra ID asks for a token with the scope of Azure DevOps and sends it as a bearer token.
	[Fact]
	public async Task AServicePrincipal_SendsTheTokenItAskedFor()
	{
		using AzureDevOpsStepsServer token = new(AzureDevOpsStepsServer.Reply(
			"200 OK", """{"access_token":"entra-token","token_type":"Bearer","expires_in":3600}"""));
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.PULL_REQUEST));
		using AzureDevOpsConnectionHost host = new(
			server.Address,
			("Auth:Kind", "OAuth2"),
			("Auth:TokenUrl", token.Address + "tenant/oauth2/v2.0/token"),
			("Auth:ClientId", "client-id"),
			("Auth:ClientSecret", "secret:config:Keys:token"),
			("Auth:Scope", "499b84ac-1321-427f-aa17-267ca6975798/.default"));

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Contains("499b84ac-1321-427f-aa17-267ca6975798%2F.default", Assert.Single(token.Messages), StringComparison.Ordinal);
		Assert.Contains("Authorization: Bearer entra-token", Assert.Single(server.Messages), StringComparison.Ordinal);
	}

	private static Task<AzureDevOpsReply<PullRequestReply>> ReadAsync(AzureDevOpsStubHost host)
		=> host.Client.GetAsync(AzureDevOpsReplies.Call(), PATH, AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsReply<PullRequestReply?>> CreateAsync(AzureDevOpsStubHost host)
		=> host.Client.SendAsync(
			AzureDevOpsReplies.Call(), HttpMethod.Post, "web/_apis/git/pullrequests", new PullRequestBody("Found a bug"),
			AzureDevOpsReplies.NewPullRequest, AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel);
}
