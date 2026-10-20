// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Proves the registered JSON HTTP activities evaluate a <see cref="JsonHttpRequestV1.PathExpression"/> with the JMESPath engine of the
/// container, so a function the host registers through dependency injection applies.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesCustomFunctionTests
{
	/// <summary>Verifies that a function registered with <c>AddJmesPathFunction</c> applies in a path expression, whichever call comes first.</summary>
	/// <param name="functionFirst">Whether the function is registered before the activities.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task GetV1Async_WithACustomFunctionInThePathExpression_AppliesIt(bool functionFirst)
	{
		using AnsweringHandler handler = new("{\"name\":\"ada\"}");
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		if (functionFirst)
		{
			_ = services.AddJmesPathFunction(new ShoutFunction());
		}

		_ = new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		if (!functionFirst)
		{
			_ = services.AddJmesPathFunction(new ShoutFunction());
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		IJsonHttpActivities activities = provider.GetRequiredKeyedService<IJsonHttpActivities>("orders");

		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("resource") { PathExpression = "shout(name)" });

		Assert.Equal("ADA", (string?)response.Content);
	}

	/// <summary>Verifies that registering the activities adds the engine, so a host that never calls <c>AddJmesPath</c> still builds them.</summary>
	[Fact]
	public void AddJsonHttpActivities_AddsTheJmesPathEngine()
	{
		ServiceCollection services = new();
		_ = new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotNull(provider.GetService<IJmesPathEngine>());
	}

	/// <summary>Verifies that a path expression without a custom function still evaluates on the default registration.</summary>
	[Fact]
	public async Task GetV1Async_WithoutACustomFunction_EvaluatesTheStandardFunctions()
	{
		using AnsweringHandler handler = new("{\"name\":\"ada\"}");
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		IJsonHttpActivities activities = provider.GetRequiredKeyedService<IJsonHttpActivities>("orders");

		JsonHttpResponseV1 response = await activities.GetV1Async(new JsonHttpRequestV1("resource") { PathExpression = "length(name)" });

		Assert.Equal(3, (int?)response.Content);
	}

	private sealed class ShoutFunction : IJmesPathFunction
	{
		public string Name => "shout";

		public int MinArguments => 1;

		public int MaxArguments => 1;

		public JsonNode? Evaluate(JmesPathArguments arguments) => JsonValue.Create(arguments[0]?.GetValue<string>()?.ToUpperInvariant());
	}

	private sealed class AnsweringHandler(string answer) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
			{
				RequestMessage = request,
				Content = new StringContent(answer, Encoding.UTF8, "application/json"),
			});
	}
}
