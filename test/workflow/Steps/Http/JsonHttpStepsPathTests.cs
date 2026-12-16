// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Http.Internal;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves <see cref="JsonHttpSteps"/> sends only a path that stays under the base address of its client, and never repeats a
/// refused one, which can carry a token.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpStepsPathTests
{
	/// <summary>Verifies that a path with a scheme or a parent segment fails every verb before any request.</summary>
	/// <param name="path">The refused path.</param>
	[Theory]
	[InlineData("..")]
	[InlineData("a/../b?token=sk-LEAK")]
	[InlineData("a/../sk-LEAK")]
	[InlineData("/../sk-LEAK")]
	[InlineData("a\\..\\sk-LEAK")]
	[InlineData("https://evil.example/sk-LEAK")]
	[InlineData("//evil.example/sk-LEAK")]
	public async Task EveryVerb_WithAPathThatLeavesTheBaseAddress_FailsWithoutARequest(string path)
	{
		FakeJsonHttpClient client = new();
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);
		JsonHttpRequestV1 request = new(path);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Func<Task>[] verbs =
		[
			() => steps.GetV1Async(request, cancellationToken),
			() => steps.PostV1Async(request, cancellationToken),
			() => steps.PutV1Async(request, cancellationToken),
			() => steps.PatchV1Async(request, cancellationToken),
			() => steps.DeleteV1Async(request, cancellationToken),
		];

		foreach (Func<Task> verb in verbs)
		{
			StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(verb).ConfigureAwait(true);

			Assert.Contains("JsonHttpRequestV1.Path", thrown.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("sk-LEAK", thrown.ToString(), StringComparison.Ordinal);
		}

		Assert.Empty(client.ObservedTokens);
	}

	/// <summary>Verifies that a relative path, dots within a segment included, still reaches the client.</summary>
	/// <param name="path">The accepted path.</param>
	[Theory]
	[InlineData("resource")]
	[InlineData("/v1/orders")]
	[InlineData("files/report..final.json")]
	[InlineData(".well-known/openid-configuration")]
	public async Task GetV1Async_WithARelativePath_SendsTheRequest(string path)
	{
		FakeJsonHttpClient client = new();
		JsonHttpSteps steps = new(client, JmesPathEngine.Default, logger: null, meterFactory: null);

		await steps.GetV1Async(new JsonHttpRequestV1(path), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Single(client.ObservedTokens);
	}

	/// <summary>
	/// Verifies the address the registered client requests: a path with a leading slash and one without name the same resource below the base
	/// address, with no double slash and no segment lost.
	/// </summary>
	/// <param name="baseAddress">The base address of the HTTP client.</param>
	/// <param name="path">The path of the request.</param>
	/// <param name="expected">The address the request must have.</param>
	[Theory]
	[InlineData("https://orders.test/", "/v1/orders", "https://orders.test/v1/orders")]
	[InlineData("https://orders.test/", "v1/orders", "https://orders.test/v1/orders")]
	[InlineData("https://orders.test/api/", "/v1/orders", "https://orders.test/api/v1/orders")]
	[InlineData("https://orders.test/api/", "v1/orders", "https://orders.test/api/v1/orders")]
	[InlineData("https://orders.test/api", "/v1/orders", "https://orders.test/api/v1/orders")]
	public async Task GetV1Async_ThroughTheRegisteredClient_RequestsThePathBelowTheBaseAddressOnce(string baseAddress, string path, string expected)
	{
		using AddressHandler handler = new();
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri(baseAddress))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = new RecordingStepWorkerBuilder(services).AddJsonHttpSteps("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		JsonHttpSteps steps = new(provider.GetRequiredKeyedService<IJsonHttpClient>("orders"), JmesPathEngine.Default, logger: null, meterFactory: null);

		await steps.GetV1Async(new JsonHttpRequestV1(path), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, handler.Address?.AbsoluteUri);
	}

	/// <summary>Verifies that the registered client refuses a path with a current-directory segment, which the step passes on, and sends nothing.</summary>
	[Fact]
	public async Task GetV1Async_WithACurrentDirectorySegment_FailsWithoutARequest()
	{
		using AddressHandler handler = new();
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/api/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = new RecordingStepWorkerBuilder(services).AddJsonHttpSteps("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		JsonHttpSteps steps = new(provider.GetRequiredKeyedService<IJsonHttpClient>("orders"), JmesPathEngine.Default, logger: null, meterFactory: null);

		await Assert.ThrowsAsync<StepFailureException>(() => steps.GetV1Async(new JsonHttpRequestV1("v1/./orders"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Null(handler.Address);
	}

	private sealed class AddressHandler : HttpMessageHandler
	{
		public Uri? Address { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Address = request.RequestUri;
			return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent("{}") });
		}
	}
}
