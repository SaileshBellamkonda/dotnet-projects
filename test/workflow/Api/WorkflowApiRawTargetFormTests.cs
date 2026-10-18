// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A request target written in a form the client never sends, the absolute form or one with a <c>#</c> in its path, reads
/// the same id as the origin form does, or is refused: never another resource.
/// </summary>
/// <remarks>
/// Runs on a real Kestrel socket with the target written by hand, because <see cref="HttpClient"/> sends only the origin
/// form and drops a fragment. Each request that is served is asserted to have reached the server with the target as
/// written. Kestrel refuses a raw <c>#</c> in the request target with 400 (RFC 9112 section 3.2.1: the origin form is a path
/// and a query), before any middleware runs, so a <c>#</c> reaches the router only as <c>%23</c>; what the router does with a
/// <c>#</c> in the path it is handed is covered without a server by <c>RawRouteValuesPolicyTests</c>.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowApiRawTargetFormTests
{
	[Theory]
	[InlineData("POST", "http://{HOST}/v1/api/default/workflows/x%2Fterminate")]
	[InlineData("GET", "http://{HOST}/v1/api/default%2Fworkflows%2Fabc")]
	[InlineData("GET", "http://{HOST}/v1/api/default/entities/counter/backlog%2Fx")]
	[InlineData("GET", "http://{HOST}/v1/api/default/workflows/a%2Fb")]
	[InlineData("GET", "http://{HOST}/v1/api/default/workflows/a%2Fb?x=1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbsoluteFormTargetWithAnEncodedSlash_IsRefused_AndReadsNothing(string method, string target)
	{
		ArgumentNullException.ThrowIfNull(target);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		FakeWorkflowClient fakeClient = new();
		using KestrelApiFactory factory = new(store, fakeClient, HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), method, target, cancellationToken).ConfigureAwait(true);

		// Kestrel decodes the slash itself for this form, so the router's values name another resource than the target does.
		Assert.Equal(404, status);
		Assert.Empty(store.Calls);
		Assert.Empty(fakeClient.Calls);
		AssertTargetSeen(factory, target.Replace("{HOST}", HostOf(factory), StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("http://{HOST}/v1/api/default/workflows/a", "state", "a")]
	[InlineData("http://{HOST}/v1/api/default/workflows/a?x=1", "state", "a")]
	[InlineData("http://{HOST}/v1/api/default/workflows/a%20b", "state", "a b")]
	[InlineData("http://{HOST}/v1/api/default/entities/counter/k", "entity", "@counter@k")]
	[InlineData("http://{HOST}/v1/api/default/entities/counter/a:b", "entity", "@counter@a:b")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbsoluteFormTargetWithoutAnEncodedSlash_IsReadAsTheOriginFormIs(string target, string kind, string expectedId)
	{
		ArgumentNullException.ThrowIfNull(target);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", target, cancellationToken).ConfigureAwait(true);

		Assert.Equal(200, status);
		(string Kind, string Id) call = Assert.Single(store.Calls);
		Assert.Equal(kind, call.Kind);
		Assert.Equal(expectedId, call.Id);
		AssertTargetSeen(factory, target.Replace("{HOST}", HostOf(factory), StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbsoluteFormTargetWithAnUppercaseScheme_IsRejectedBeforeItReachesTheApi()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", "HTTP://{HOST}/v1/api/default/workflows/a%2Fb", cancellationToken).ConfigureAwait(true);

		Assert.Equal(400, status);
		Assert.Empty(store.Calls);
		Assert.Empty(factory.Requests);
	}

	[Theory]
	[InlineData("/v1/api/default/workflows/a%2Fb%23frag", "state", "a/b#frag")]
	[InlineData("/v1/api/default/workflows/a%23frag", "state", "a#frag")]
	[InlineData("/v1/api/default/workflows/a%23b%2Fc", "state", "a#b/c")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEncodedHashInThePath_IsPartOfTheId_AsItIsForTheRouter(string target, string kind, string expectedId)
	{
		ArgumentNullException.ThrowIfNull(target);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", target, cancellationToken).ConfigureAwait(true);

		Assert.Equal(200, status);
		(string Kind, string Id) call = Assert.Single(store.Calls);
		Assert.Equal(kind, call.Kind);
		Assert.Equal(expectedId, call.Id);
		AssertTargetSeen(factory, target);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbsoluteFormTargetOfAnEntityKeyWithASlash_IsReadAsTheOriginFormIs_AndRefusedAsOutsideTheRule()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", "http://{HOST}/v1/api/default/entities/counter/a/b", cancellationToken).ConfigureAwait(true);

		Assert.Equal(400, status);
		Assert.Empty(store.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEncodedHashInAnEntityKey_IsPartOfTheKey_AndRefusedAsOutsideTheRule()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		using KestrelApiFactory factory = new(store, new FakeWorkflowClient(), HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", "/v1/api/default/entities/counter/a%23b%2Fc", cancellationToken).ConfigureAwait(true);

		Assert.Equal(400, status);
		Assert.Empty(store.Calls);
	}

	[Theory]
	[InlineData("/v1/api/default/workflows/a%2Fb#frag")]
	[InlineData("/v1/api/default/workflows/a#frag")]
	[InlineData("/v1/api/default/workflows/a#b%2Fc")]
	[InlineData("/v1/api/default/entities/counter/a#b%2Fc")]
	[InlineData("/v1/api/default/workflows/a%2Fb#/../x")]
	[InlineData("/v1/api/default/workflows/a%2Fb#frag/../../x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHashInTheTarget_IsRefusedByTheServer_AndNeverReadAsAnId(string target)
	{
		ArgumentNullException.ThrowIfNull(target);

		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IdRecordingWorkflowStore store = new();
		FakeWorkflowClient fakeClient = new();
		using KestrelApiFactory factory = new(store, fakeClient, HttpProtocols.Http1);

		int status = await RawHttpRequest.SendAsync(factory.Start(), "GET", target, cancellationToken).ConfigureAwait(true);

		// Kestrel answers 400 to a request target that holds a '#', before the host sees the request.
		Assert.Equal(400, status);
		Assert.Empty(store.Calls);
		Assert.Empty(fakeClient.Calls);
		Assert.Empty(factory.Requests);
	}

	private static string HostOf(KestrelApiFactory factory) => factory.ClientOptions.BaseAddress.Authority;

	private static void AssertTargetSeen(KestrelApiFactory factory, string expectedTarget)
	{
		IReadOnlyList<(string Protocol, string RawTarget)> requests = factory.Requests;

		// The precondition of every assertion above: the server had the raw target, and it is the one that was written.
		Assert.Contains(requests, request => string.Equals(request.RawTarget, expectedTarget, StringComparison.Ordinal));
		Assert.All(requests, request => Assert.False(string.IsNullOrEmpty(request.RawTarget), "A request reached the server with no raw target."));
	}
}
