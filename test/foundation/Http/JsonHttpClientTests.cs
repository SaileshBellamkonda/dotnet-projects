// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Serialization;

namespace GoldBull.Http;

/// <summary>
/// Tests that <see cref="IJsonHttpClient"/> keeps every request on the host its client is configured for, and what it sends with and without a body.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class JsonHttpClientTests
{
	[Theory]
	[InlineData("https://other.example/x")]
	[InlineData("//other.example/x")]
	public async Task GetAsync_WithAnAbsoluteLookingPath_StaysOnTheConfiguredHost(string path)
	{
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
		ServiceCollection services = new();
		_ = services.AddHttpClient("json", client => client.BaseAddress = new Uri("https://base.example/api/"))
			.ConfigurePrimaryHttpMessageHandler(() => stub);
		_ = services.AddJsonHttpClient("json");
		using ServiceProvider provider = services.BuildServiceProvider();
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		using HttpResponseMessage response = await json.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

		RecordedRequest request = Assert.Single(stub.Requests);
		Assert.Equal("base.example", request.Uri?.Host);
	}

	[Theory]
	[MemberData(nameof(BaseAddressesAndPaths))]
	public async Task GetAsync_WithOrWithoutLeadingSlashes_RequestsThePathBelowTheBaseAddress(string baseAddress, string path)
	{
		ArgumentNullException.ThrowIfNull(baseAddress);
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
		using ServiceProvider provider = Register(stub, baseAddress: baseAddress);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		using HttpResponseMessage response = await json.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal($"{baseAddress.TrimEnd('/')}/v1/orders", Assert.Single(stub.Requests).Uri?.AbsoluteUri);
	}

	[Theory]
	[InlineData("//other.example/x")]
	[InlineData("///other.example/x")]
	[InlineData("\\\\other.example\\x")]
	[InlineData("/\\other.example/x")]
	[InlineData("\\/other.example/x")]
	[InlineData("%2F%2Fother.example/x")]
	[InlineData("/\t/other.example/x")]
	[InlineData("https://other.example/x")]
	[InlineData("/https://other.example/x")]
	public async Task GetAsync_WithAPathThatNamesAnotherHost_StaysOnTheHostOfTheBaseAddress(string path)
	{
		foreach (string baseAddress in (string[])["https://api.example/", "https://api.example/api/"])
		{
			foreach (UrlResolutionMode resolution in (UrlResolutionMode[])[UrlResolutionMode.RefitLegacy, UrlResolutionMode.Rfc3986])
			{
				using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
				RefitSettings settings = RefitSettings.ForJsonContext(CallerJsonContext.Default);
				settings.UrlResolution = resolution;
				using ServiceProvider provider = Register(stub, settings, baseAddress);
				IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

				using HttpResponseMessage response = await json.GetAsync(path, cancellationToken: TestContext.Current.CancellationToken);

				Assert.Equal("api.example", Assert.Single(stub.Requests).Uri?.Host);
			}
		}
	}

	[Theory]
	[MemberData(nameof(CallsWithoutABody))]
	public async Task Send_WithoutABody_SendsNoText(string method, string overload, string path)
	{
		RecordedRequest request = await SendAsync(method, overload, (json, call, cancellationToken) => call switch
		{
			("GET", "raw") => json.GetAsync(path, cancellationToken: cancellationToken),
			("GET", "typedResponse") => json.GetAsync<Order>(path, cancellationToken: cancellationToken),
			("POST", "raw") => json.PostAsync(path, cancellationToken: cancellationToken),
			("POST", "typedResponse") => json.PostAsync<Order>(path, cancellationToken: cancellationToken),
			("PUT", "raw") => json.PutAsync(path, cancellationToken: cancellationToken),
			("PUT", "typedResponse") => json.PutAsync<Order>(path, cancellationToken: cancellationToken),
			("PATCH", "raw") => json.PatchAsync(path, cancellationToken: cancellationToken),
			("PATCH", "typedResponse") => json.PatchAsync<Order>(path, cancellationToken: cancellationToken),
			("DELETE", "raw") => json.DeleteAsync(path, cancellationToken: cancellationToken),
			("DELETE", "typedResponse") => json.DeleteAsync<Order>(path, cancellationToken: cancellationToken),
			_ => throw new InvalidOperationException(),
		});

		Assert.Equal(method, request.Method.Method);
		Assert.Equal("https://api.example/orders/7", request.Uri?.AbsoluteUri);
		Assert.Equal("application/json", request.Accept);
		if (method == "GET")
		{
			Assert.Null(request.Body);
			Assert.Null(request.ContentType);
			Assert.Null(request.ContentLength);
		}
		else
		{
			// The Content-Type header of the interface gives these verbs an empty content to carry it
			Assert.Equal(string.Empty, request.Body);
			Assert.Equal("application/json", request.ContentType);
			Assert.Equal(0, request.ContentLength);
		}
	}

	[Theory]
	[MemberData(nameof(CallsWithABody))]
	public async Task Send_WithABody_SendsItAsJson(string method, string overload, string path)
	{
		RecordedRequest request = await SendAsync(method, overload, (json, call, cancellationToken) => call switch
		{
			("GET", "node") => json.GetAsync(path, new JsonObject { ["id"] = 7 }, cancellationToken: cancellationToken),
			("GET", "typed") => json.GetAsync(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("GET", "typedResponse") => json.GetAsync<Order, Order>(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("POST", "node") => json.PostAsync(path, new JsonObject { ["id"] = 7 }, cancellationToken: cancellationToken),
			("POST", "typed") => json.PostAsync(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("POST", "typedResponse") => json.PostAsync<Order, Order>(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("PUT", "node") => json.PutAsync(path, new JsonObject { ["id"] = 7 }, cancellationToken: cancellationToken),
			("PUT", "typed") => json.PutAsync(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("PUT", "typedResponse") => json.PutAsync<Order, Order>(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("PATCH", "node") => json.PatchAsync(path, new JsonObject { ["id"] = 7 }, cancellationToken: cancellationToken),
			("PATCH", "typed") => json.PatchAsync(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("PATCH", "typedResponse") => json.PatchAsync<Order, Order>(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("DELETE", "node") => json.DeleteAsync(path, new JsonObject { ["id"] = 7 }, cancellationToken: cancellationToken),
			("DELETE", "typed") => json.DeleteAsync(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			("DELETE", "typedResponse") => json.DeleteAsync<Order, Order>(path, new Order { Id = 7 }, cancellationToken: cancellationToken),
			_ => throw new InvalidOperationException(),
		});

		Assert.Equal(method, request.Method.Method);
		Assert.Equal("https://api.example/orders/7", request.Uri?.AbsoluteUri);
		Assert.Equal("{\"id\":7}", request.Body);
		Assert.Equal("application/json", request.ContentType);
		// Sent chunked: the registration does not ask Refit to buffer the body
		Assert.Null(request.ContentLength);
	}

	[Fact]
	public async Task Send_WithADictionaryOfItsConcreteType_SendsItAsTheBody()
	{
		Dictionary<string, string> form = new(StringComparer.Ordinal) { ["k"] = "v" };

		RecordedRequest request = await SendAsync("POST", "concrete", (json, _, cancellationToken) => json.PostAsync("orders/7", form, cancellationToken: cancellationToken));

		Assert.Equal("{\"k\":\"v\"}", request.Body);
		Assert.Equal(string.Empty, request.Uri?.Query);
	}

	[Fact]
	public async Task Send_WithAQueryPassedByName_SendsNoBody()
	{
		IDictionary<string, string> query = new Dictionary<string, string>(StringComparer.Ordinal) { ["k"] = "v" };

		RecordedRequest request = await SendAsync("GET", "named", (json, _, cancellationToken) => json.GetAsync("orders/7", query: query, cancellationToken: cancellationToken));

		Assert.Equal("?k=v", request.Uri?.Query);
		Assert.Null(request.Body);
	}

	[Fact]
	public async Task Send_WithTheDefaultSettings_SendsAndReadsAJsonDocumentAsItIs()
	{
		const string ANSWER = "{\"ID\":\"5\",\"day\":\"friday\",\"any\":6}";
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ANSWER, Encoding.UTF8, "application/json") }));
		using ServiceProvider provider = Register(stub);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		using ApiResponse<JsonObject> response = await json.PostAsync<JsonObject, JsonObject>("orders", new JsonObject { ["Id"] = 1, ["b"] = null }, cancellationToken: TestContext.Current.CancellationToken);

		// Names and nulls of a document are sent as they are
		Assert.Equal("{\"Id\":1,\"b\":null}", Assert.Single(stub.Requests).Body);
		Assert.Equal(ANSWER, response.Content?.ToJsonString());
	}

	[Fact]
	public async Task Send_WithTheDefaultSettings_RefusesATypeOfTheCallers()
	{
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
		using ServiceProvider provider = Register(stub);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		Exception? failure = await Record.ExceptionAsync(() => json.PostAsync("orders", new Order { Id = 1 }, cancellationToken: TestContext.Current.CancellationToken));

		_ = Assert.IsType<NotSupportedException>(failure?.GetBaseException());
		Assert.Empty(stub.Requests);
	}

	[Fact]
	public async Task Send_WithTheDefaultSettings_ReadsASingleValueButDoesNotSendOne()
	{
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("5", Encoding.UTF8, "application/json") }));
		using ServiceProvider provider = Register(stub);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		using ApiResponse<JsonValue> response = await json.GetAsync<JsonValue>("orders", cancellationToken: TestContext.Current.CancellationToken);
		// The run-time type of a single value is internal to System.Text.Json, so no source-generated context can list it
		Exception? failure = await Record.ExceptionAsync(() => json.PostAsync<JsonNode>("orders", JsonValue.Create("v")!, cancellationToken: TestContext.Current.CancellationToken));

		Assert.Equal(5, response.Content?.GetValue<int>());
		_ = Assert.IsType<NotSupportedException>(failure?.GetBaseException());
		_ = Assert.Single(stub.Requests);
	}

	[Fact]
	public async Task Send_WithTheDefaultSettings_ReadsTheProblemDetailsOfAnError()
	{
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
		{
			Content = new StringContent("{\"title\":\"Rejected\",\"status\":400}", Encoding.UTF8, "application/problem+json"),
		}));
		using ServiceProvider provider = Register(stub);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		using ApiResponse<JsonObject> response = await json.GetAsync<JsonObject>("orders", cancellationToken: TestContext.Current.CancellationToken);

		ValidationApiException error = Assert.IsType<ValidationApiException>(response.Error);
		Assert.Equal("Rejected", error.Content?.Title);
	}

	public static TheoryData<string, string> BaseAddressesAndPaths()
	{
		TheoryData<string, string> cases = [];
		foreach (string baseAddress in (string[])["https://api.example", "https://api.example/", "https://api.example/api", "https://api.example/api/"])
		{
			foreach (string path in (string[])["v1/orders", "/v1/orders", "//v1/orders", "///v1/orders"])
			{
				cases.Add(baseAddress, path);
			}
		}

		return cases;
	}

	public static TheoryData<string, string, string> CallsWithoutABody() => Calls("raw", "typedResponse");

	public static TheoryData<string, string, string> CallsWithABody() => Calls("node", "typed", "typedResponse");

	private static TheoryData<string, string, string> Calls(params string[] overloads)
	{
		TheoryData<string, string, string> calls = [];
		foreach (string method in (string[])["GET", "POST", "PUT", "PATCH", "DELETE"])
		{
			foreach (string overload in overloads)
			{
				calls.Add(method, overload, "orders/7");
				calls.Add(method, overload, "/orders/7");
			}
		}

		return calls;
	}

	private static async Task<RecordedRequest> SendAsync(string method, string overload, Func<IJsonHttpClient, (string, string), CancellationToken, Task> send)
	{
		using StubHttpMessageHandler stub = new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") }));
		// A type of the caller needs the caller's context; a JSON document and a call without a body use the registration as it is
		RefitSettings? settings = overload is "typed" or "typedResponse" or "concrete" ? RefitSettings.ForJsonContext(CallerJsonContext.Default) : null;
		using ServiceProvider provider = Register(stub, settings);
		IJsonHttpClient json = provider.GetRequiredKeyedService<IJsonHttpClient>("json");

		await send(json, (method, overload), TestContext.Current.CancellationToken).ConfigureAwait(true);

		return Assert.Single(stub.Requests);
	}

	private static ServiceProvider Register(StubHttpMessageHandler stub, RefitSettings? settings = null, string baseAddress = "https://api.example/")
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient("json", client => client.BaseAddress = new Uri(baseAddress))
			.ConfigurePrimaryHttpMessageHandler(() => stub);
		_ = services.AddJsonHttpClient("json", settings: settings);
		return services.BuildServiceProvider();
	}

	private sealed class Order
	{
		public int Id { get; set; }
	}

	[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
	[JsonSerializable(typeof(Order))]
	[JsonSerializable(typeof(JsonObject))]
	[JsonSerializable(typeof(Dictionary<string, string>))]
	private sealed partial class CallerJsonContext : JsonSerializerContext;
}
