// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Proves that a host can send and read types of its own with the client that <c>AddJsonHttpSteps</c> registers.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonHttpStepsClientSerializationTests
{
	/// <summary>Verifies camel case names, enums as camel case text, a number read from text and a primitive read into an object member.</summary>
	[Fact]
	public async Task RegisteredClient_SerializesATypeOfTheHost()
	{
		using AnsweringHandler handler = new("{\"NUMBER\":\"5\",\"day\":\"friday\",\"any\":6}");
		ServiceCollection services = new();
		_ = services.AddHttpClient("orders", client => client.BaseAddress = new Uri("https://orders.test/"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		_ = new RecordingStepWorkerBuilder(services).AddJsonHttpSteps("orders");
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
