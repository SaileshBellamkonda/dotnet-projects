// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves that the steps, over the client their registration builds, never send a request without a body as the text of a JSON null.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpStepsMissingBodyTests
{
	/// <summary>Verifies that a GET has no content and the other verbs have an empty one.</summary>
	/// <param name="method">The HTTP method of the step.</param>
	/// <param name="content">The expected body text, or <see langword="null"/> for no content.</param>
	[Theory]
	[InlineData("GET", null)]
	[InlineData("POST", "")]
	[InlineData("PUT", "")]
	[InlineData("PATCH", "")]
	[InlineData("DELETE", "")]
	public async Task Step_WithoutABody_SendsNoText(string method, string? content)
	{
		using BodyRecordingHandler handler = new();
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = new RecordingStepWorkerBuilder(services).AddJsonHttpSteps("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		IJsonHttpSteps steps = provider.GetRequiredKeyedService<IJsonHttpSteps>("orders");
		JsonHttpRequestV1 request = new("orders/42");
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Task<JsonHttpResponseV1> sending = method switch
		{
			"GET" => steps.GetV1Async(request, cancellationToken),
			"POST" => steps.PostV1Async(request, cancellationToken),
			"PUT" => steps.PutV1Async(request, cancellationToken),
			"PATCH" => steps.PatchV1Async(request, cancellationToken),
			_ => steps.DeleteV1Async(request, cancellationToken),
		};
		_ = await sending.ConfigureAwait(true);

		Assert.Equal(content, Assert.Single(handler.Bodies));
	}

	/// <summary>A primary handler that records the body text of every request, <see langword="null"/> for a request without content.</summary>
	private sealed class BodyRecordingHandler : HttpMessageHandler
	{
		public List<string?> Bodies { get; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}
}
