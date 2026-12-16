// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.DTFx.Activities.Http.Internal;

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Proves that a host can send and read types of its own with the client that <c>AddJsonHttpActivities</c> registers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpActivitiesClientSerializationTests
{
	/// <summary>Verifies camel case names, enums as camel case text, a number read from text and a primitive read into an object member.</summary>
	[Fact]
	public async Task RegisteredClient_SerializesATypeOfTheHost()
	{
		using AnsweringHandler handler = new("{\"NUMBER\":\"5\",\"day\":\"friday\",\"any\":6}");
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		IJsonHttpClient client = provider.GetRequiredKeyedService<IJsonHttpClient>("orders");

		using ApiResponse<HostOrder> response = await client.PostAsync<HostOrder, HostOrder>("orders", new HostOrder { Number = 1, Day = DayOfWeek.Monday }, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal("{\"number\":1,\"day\":\"monday\",\"any\":null}", handler.Sent);
		Assert.Equal(5, response.Content?.Number);
		Assert.Equal(DayOfWeek.Friday, response.Content?.Day);
		Assert.Equal(6L, response.Content?.Any);

		// A step's body can be a single value
		using HttpResponseMessage single = await client.PostAsync<JsonNode>("orders", JsonValue.Create("v")!, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal("\"v\"", handler.Sent);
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
		using RecordingHttpMessageHandler handler = new();
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri(baseAddress))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		JsonHttpActivities activities = new(provider.GetRequiredKeyedService<IJsonHttpClient>("orders"), JmesPathEngine.Default, logger: null, meterFactory: null);

		await activities.GetV1Async(new JsonHttpRequestV1(path));

		Assert.Equal(expected, Assert.Single(handler.Requests).RequestUri?.AbsoluteUri);
	}

	/// <summary>
	/// Verifies that no path of an activity input makes the registered client send the request to a host other than that of its base address.
	/// </summary>
	/// <param name="path">The path of the request.</param>
	[Theory]
	[InlineData("//evil.example/x")]
	[InlineData("///evil.example/x")]
	[InlineData("https://evil.example/x")]
	[InlineData("/https://evil.example/x")]
	[InlineData("\\\\evil.example\\x")]
	[InlineData("/\\evil.example/x")]
	[InlineData("%2F%2Fevil.example/x")]
	[InlineData("/\t/evil.example/x")]
	public async Task GetV1Async_WithAPathThatNamesAnotherHost_StaysOnTheHostOfTheBaseAddress(string path)
	{
		foreach (string baseAddress in (string[])["https://orders.test/", "https://orders.test/api/"])
		{
			using RecordingHttpMessageHandler handler = new();
			ServiceCollection services = new();
			_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri(baseAddress))
				.ConfigurePrimaryHttpMessageHandler(() => handler);
			new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
			using ServiceProvider provider = services.BuildServiceProvider();
			JsonHttpActivities activities = new(provider.GetRequiredKeyedService<IJsonHttpClient>("orders"), JmesPathEngine.Default, logger: null, meterFactory: null);

			await activities.GetV1Async(new JsonHttpRequestV1(path));

			Assert.Equal("orders.test", Assert.Single(handler.Requests).RequestUri?.Host);
		}
	}

	/// <summary>
	/// Verifies that the registered client refuses a path with a dot segment, which could leave the path of its base address, and sends nothing.
	/// </summary>
	/// <param name="path">The path of the request.</param>
	[Theory]
	[InlineData("..")]
	[InlineData("/../x")]
	[InlineData("a/../../../x")]
	[InlineData("v1/./orders")]
	public async Task GetV1Async_WithADotSegmentInThePath_FailsAndSendsNothing(string path)
	{
		using RecordingHttpMessageHandler handler = new();
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/api/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		new RecordingWorkerBuilder(services).AddJsonHttpActivities("orders");
		using ServiceProvider provider = services.BuildServiceProvider();
		JsonHttpActivities activities = new(provider.GetRequiredKeyedService<IJsonHttpClient>("orders"), JmesPathEngine.Default, logger: null, meterFactory: null);

		DurableTaskFailureException thrown = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.GetV1Async(new JsonHttpRequestV1(path)));

		Assert.IsType<ArgumentException>(thrown.InnerException);
		Assert.Empty(handler.Requests);
	}

	private sealed class HostOrder
	{
		public int Number { get; set; }

		public DayOfWeek Day { get; set; }

		public object? Any { get; set; }
	}

	private sealed class AnsweringHandler(string answer) : HttpMessageHandler
	{
		public string? Sent { get; private set; }

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(answer, Encoding.UTF8, "application/json") };
		}
	}
}
