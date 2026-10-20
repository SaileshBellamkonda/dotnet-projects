// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Http.Internal;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Tests of <see cref="DTFxActivitiesHttpDurableTaskWorkerBuilderExtensions.AddJsonHttpActivities(IDurableTaskWorkerBuilder, string, string?, string?, RefitSettings?)"/>:
/// what it registers, and the registered activities run end to end over the real Refit client and an in-process HTTP handler, through the activity runner the worker uses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesRegistrationTests
{
	private const string SERVICE_KEY = "orders";
	private const string CLIENT_NAME = "orders-api";

	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>
	/// Verifies that the five activities are registered under the service key prefix, all at version V1, and that the builder is returned for chaining.
	/// </summary>
	[Fact]
	public void AddJsonHttpActivities_WithAServiceKey_RegistersTheFiveActivitiesUnderThePrefixedNames()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		IDurableTaskWorkerBuilder returned = builder.AddJsonHttpActivities(SERVICE_KEY);

		// Assert
		Assert.Same(builder, returned);
		string[] expected = ["orders/JsonHttpDelete", "orders/JsonHttpGet", "orders/JsonHttpPatch", "orders/JsonHttpPost", "orders/JsonHttpPut"];
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual);
		Assert.All(builder.Activities, static a => Assert.Equal("V1", a.Version));
	}

	/// <summary>
	/// Verifies that the activities are a keyed transient service.
	/// </summary>
	[Fact]
	public void AddJsonHttpActivities_WithAServiceKey_RegistersAKeyedTransientActivities()
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new();
		using ActivityHost host = new(handler);

		// Act
		IJsonHttpActivities first = host.Provider.GetRequiredKeyedService<IJsonHttpActivities>(SERVICE_KEY);
		IJsonHttpActivities second = host.Provider.GetRequiredKeyedService<IJsonHttpActivities>(SERVICE_KEY);

		// Assert
		Assert.IsType<JsonHttpActivities>(first);
		Assert.NotSame(first, second);
	}

	/// <summary>
	/// Verifies that the HTTP client is registered under the service key when no separate client key is given.
	/// </summary>
	[Fact]
	public void AddJsonHttpActivities_WithoutAClientServiceKey_RegistersTheClientUnderTheServiceKey()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		builder.AddJsonHttpActivities(SERVICE_KEY);

		// Assert
		Assert.Contains(services, static d => d.ServiceType == typeof(IJsonHttpClient) && Equals(d.ServiceKey, SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that a separate client key registers the HTTP client under that key and not under the service key.
	/// </summary>
	[Fact]
	public void AddJsonHttpActivities_WithAClientServiceKey_RegistersTheClientUnderThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		builder.AddJsonHttpActivities(SERVICE_KEY, jsonHttpClientServiceKey: "orders-client");

		// Assert
		Assert.Contains(services, static d => d.ServiceType == typeof(IJsonHttpClient) && Equals(d.ServiceKey, "orders-client"));
		Assert.DoesNotContain(services, static d => d.ServiceType == typeof(IJsonHttpClient) && Equals(d.ServiceKey, SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that a null builder is rejected.
	/// </summary>
	[Fact]
	public void AddJsonHttpActivities_WithANullBuilder_ThrowsArgumentNullException()
	{
		// Arrange
		IDurableTaskWorkerBuilder builder = null!;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => builder.AddJsonHttpActivities(SERVICE_KEY));

		// Assert
		Assert.Equal("builder", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a missing or blank service key is rejected.
	/// </summary>
	/// <param name="serviceKey">The service key under test.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void AddJsonHttpActivities_WithAMissingServiceKey_Throws(string? serviceKey)
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => builder.AddJsonHttpActivities(serviceKey!));

		// Assert
		Assert.Equal("serviceKey", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a GET reaches the server with the path, query and headers of the request, and that the response comes back through the activity runner as a deserialized response model.
	/// </summary>
	[Fact]
	public async Task GetActivity_RunThroughTheRunner_SendsTheRequestAndReturnsTheResponseModel()
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new()
		{
			Respond = static _ =>
			{
				HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new StringContent("""{"id":42,"name":"widget"}""", Encoding.UTF8, "application/json") };
				response.Headers.Add("X-Reply", "pong");
				return response;
			},
		};
		using ActivityHost host = new(handler);
		JsonHttpRequestV1 request = new("orders/42", Query: new Dictionary<string, string> { ["expand"] = "lines" }, Headers: new Dictionary<string, string> { ["X-Request-Source"] = "nightly-sync" });

		// Act
		JsonHttpResponseV1 result = await host.RunAsync("orders/JsonHttpGet", request);

		// Assert
		RecordingHttpMessageHandler.RecordedRequest sent = Assert.Single(handler.Requests);
		Assert.Equal("GET", sent.Method);
		Assert.Equal(new Uri("https://orders.test/orders/42?expand=lines"), sent.RequestUri);
		Assert.Equal(["nightly-sync"], sent.Headers["X-Request-Source"]);
		Assert.Equal(HttpStatusCode.OK, result.StatusCode);
		Assert.True(JToken.DeepEquals(JToken.Parse("""{"id":42,"name":"widget"}"""), result.Content));
		Assert.NotNull(result.Headers);
		Assert.Equal(["pong"], result.Headers["X-Reply"]);
	}

	/// <summary>
	/// Verifies that a POST sends the JSON body of the request.
	/// </summary>
	[Fact]
	public async Task PostActivity_RunThroughTheRunner_SendsTheJsonBody()
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new()
		{
			Respond = static _ => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("""{"id":7}""", Encoding.UTF8, "application/json") },
		};
		using ActivityHost host = new(handler);
		JsonHttpRequestV1 request = new("orders", Body: JObject.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3}}"""));

		// Act
		JsonHttpResponseV1 result = await host.RunAsync("orders/JsonHttpPost", request);

		// Assert
		RecordingHttpMessageHandler.RecordedRequest sent = Assert.Single(handler.Requests);
		Assert.Equal("POST", sent.Method);
		Assert.Equal(new Uri("https://orders.test/orders"), sent.RequestUri);
		Assert.Equal("application/json", sent.ContentType);
		Assert.True(JToken.DeepEquals(JToken.Parse("""{"name":"widget","tags":["a","b"],"nested":{"count":3}}"""), JToken.Parse(sent.Content!)));
		Assert.Equal(HttpStatusCode.Created, result.StatusCode);
		Assert.True(JToken.DeepEquals(JToken.Parse("""{"id":7}"""), result.Content));
	}

	/// <summary>
	/// Verifies that each of the five registered activities sends the HTTP method it is named after.
	/// </summary>
	/// <param name="activityName">The registered activity name.</param>
	/// <param name="method">The expected HTTP method.</param>
	[Theory]
	[InlineData("orders/JsonHttpGet", "GET")]
	[InlineData("orders/JsonHttpPost", "POST")]
	[InlineData("orders/JsonHttpPut", "PUT")]
	[InlineData("orders/JsonHttpPatch", "PATCH")]
	[InlineData("orders/JsonHttpDelete", "DELETE")]
	public async Task Activity_RunThroughTheRunner_SendsTheMatchingHttpMethod(string activityName, string method)
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new();
		using ActivityHost host = new(handler);

		// Act
		await host.RunAsync(activityName, new JsonHttpRequestV1("orders/42"));

		// Assert
		RecordingHttpMessageHandler.RecordedRequest sent = Assert.Single(handler.Requests);
		Assert.Equal(method, sent.Method);
	}

	/// <summary>
	/// Verifies that a request without a body is never sent as the text of a JSON null: a GET has no content, and the other verbs have an empty one.
	/// </summary>
	/// <param name="activityName">The registered activity name.</param>
	/// <param name="content">The expected body text, or <see langword="null"/> for no content.</param>
	[Theory]
	[InlineData("orders/JsonHttpGet", null)]
	[InlineData("orders/JsonHttpPost", "")]
	[InlineData("orders/JsonHttpPut", "")]
	[InlineData("orders/JsonHttpPatch", "")]
	[InlineData("orders/JsonHttpDelete", "")]
	public async Task Activity_WithoutABody_SendsNoText(string activityName, string? content)
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new();
		using ActivityHost host = new(handler);

		// Act
		await host.RunAsync(activityName, new JsonHttpRequestV1("orders/42"));

		// Assert
		RecordingHttpMessageHandler.RecordedRequest sent = Assert.Single(handler.Requests);
		Assert.Equal(content, sent.Content);
	}

	/// <summary>
	/// Verifies that the raw body of an error response survives the trip back through the history serializer.
	/// </summary>
	[Fact]
	public async Task Activity_OnAnErrorStatusWithOnErrorReturnContent_ReturnsTheRawBodyInTheResponseModel()
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new()
		{
			Respond = static _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("no such order", Encoding.UTF8, "text/plain") },
		};
		using ActivityHost host = new(handler);
		JsonHttpRequestV1 request = new("orders/7") { Options = JsonHttpRequestOptions.OnErrorReturnContent };

		// Act
		JsonHttpResponseV1 result = await host.RunAsync("orders/JsonHttpGet", request);

		// Assert
		Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
		Assert.Equal("no such order", result.RawContent);
		Assert.Null(result.Content);
	}

	/// <summary>
	/// Verifies that an error status with OnErrorRaiseException fails the activity run, carrying the status code and the body of the error response.
	/// </summary>
	[Fact]
	public async Task Activity_OnAnErrorStatusWithOnErrorRaiseException_FailsTheRunWithTheStatusAndTheBody()
	{
		// Arrange
		using RecordingHttpMessageHandler handler = new()
		{
			Respond = static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("upstream exploded", Encoding.UTF8, "text/plain") },
		};
		using ActivityHost host = new(handler);
		JsonHttpRequestV1 request = new("orders/7") { Options = JsonHttpRequestOptions.OnErrorRaiseException };

		// Act
		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => host.RunAsync("orders/JsonHttpGet", request));

		// Assert
		Assert.Contains("500", thrown.Message, StringComparison.Ordinal);
		Assert.EndsWith("upstream exploded", thrown.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A service provider with the activities registered over a named HTTP client that is served by an in-process handler, plus a way to run a registered activity the way the worker does.
	/// </summary>
	private sealed class ActivityHost : IDisposable
	{
		private readonly RecordingWorkerBuilder _builder;

		public ActivityHost(RecordingHttpMessageHandler handler)
		{
			ServiceCollection services = [];
			services.AddLogging();
			services.AddMetrics();
			services.AddHttpClient(CLIENT_NAME, static client => client.BaseAddress = new Uri("https://orders.test"))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
			_builder = new RecordingWorkerBuilder(services);
			_builder.AddJsonHttpActivities(SERVICE_KEY, httpClientName: CLIENT_NAME);
			Provider = services.BuildServiceProvider();
		}

		public ServiceProvider Provider { get; }

		public async Task<JsonHttpResponseV1> RunAsync(string activityName, JsonHttpRequestV1 request)
		{
			RecordingWorkerBuilder.RegisteredActivity registered = _builder.Activities.Single(a => a.Name == activityName);
			TaskActivity activity = registered.Factory(Provider);
			object[] arguments = [request];
			TaskContext context = new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });

			string output = await activity.RunAsync(context, _converter.Serialize(arguments));

			return _converter.Deserialize<JsonHttpResponseV1>(output);
		}

		public void Dispose() => Provider.Dispose();
	}
}
