// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves <see cref="JsonHttpSteps"/> threads its <see cref="CancellationToken"/> parameter through to
/// <see cref="IJsonHttpClient"/> and combines it with <see cref="JsonHttpRequestV1.Timeout"/> so either one
/// ends the request.
/// </summary>
public sealed class JsonHttpStepsCancellationTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "Deliberately omitted -- this test's whole point is proving no token defaults to CancellationToken.None.")]
	public async Task GetV1Async_WithNoTimeoutOrToken_PassesCancellationNoneToTheClient()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		await steps.GetV1Async(new JsonHttpRequestV1("resource") { Options = JsonHttpRequestOptions.SkipContent });

		CancellationToken observed = Assert.Single(client.ObservedTokens);
		Assert.Equal(CancellationToken.None, observed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithNoTimeout_PassesTheCallersTokenThroughUnchanged()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);
		using CancellationTokenSource caller = new();

		await steps.GetV1Async(new JsonHttpRequestV1("resource") { Options = JsonHttpRequestOptions.SkipContent }, caller.Token);

		Assert.Equal(caller.Token, Assert.Single(client.ObservedTokens));
	}

	/// <summary>A request whose <see cref="JsonHttpRequestV1.Timeout"/> elapses is canceled even though the caller's own token never fires.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithATimeoutThatElapses_ThrowsStepFailureExceptionWrappingOperationCanceled()
	{
		FakeJsonHttpClient client = new() { Respond = NeverRespondsAsync };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);
		JsonHttpRequestV1 request = new("resource") { Timeout = TimeSpan.FromMilliseconds(1) };

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => steps.GetV1Async(request, TestContext.Current.CancellationToken));

		Assert.IsAssignableFrom<OperationCanceledException>(thrown.InnerException);
	}

	/// <summary>
	/// The caller's own token still ends the request even when a longer <see cref="JsonHttpRequestV1.Timeout"/> is also set,
	/// and the cancellation surfaces as itself rather than as a step failure so the dispatcher can tell an abort from a failure.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithATimeoutSet_TheCallersOwnTokenCancelsTheRequestAsOperationCanceled()
	{
		FakeJsonHttpClient client = new() { Respond = NeverRespondsAsync };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);
		using CancellationTokenSource caller = new();
		JsonHttpRequestV1 request = new("resource") { Timeout = TimeSpan.FromMinutes(5) };

		Task<JsonHttpResponseV1> resultTask = steps.GetV1Async(request, caller.Token);
		await caller.CancelAsync();

		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resultTask);
		Assert.IsNotType<StepFailureException>(thrown);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetV1Async_WithNoTimeoutConfigured_SucceedsNormally()
	{
		FakeJsonHttpClient client = new() { Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)) };
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		JsonHttpResponseV1 response = await steps.GetV1Async(new JsonHttpRequestV1("resource") { Options = JsonHttpRequestOptions.SkipContent }, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	/// <summary>Awaits forever unless <paramref name="cancellationToken"/> fires, in which case the await itself throws.</summary>
	private static async Task<HttpResponseMessage> NeverRespondsAsync(CancellationToken cancellationToken)
	{
		await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		throw new UnreachableException();
	}
}
