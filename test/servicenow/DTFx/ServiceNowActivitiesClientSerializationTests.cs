// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Refit;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Proves that a host can send and read types of its own with the clients that the ServiceNow activity registrations add.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowActivitiesClientSerializationTests
{
	private const string CLIENT_KEY = "ServiceNow";
	private const string ANSWERED_ORDER = "{\"result\":{\"NUMBER\":\"5\",\"day\":\"friday\",\"any\":6}}";
	private const string SENT_ORDER = "{\"number\":1,\"day\":\"monday\",\"any\":null}";

	/// <summary>
	/// Verifies camel case names, enums as camel case text, a number read from text and a primitive read into an object member, for each
	/// registration of a Table API client, without settings and with settings of the host that name no JSON context.
	/// </summary>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task RegisteredTableClient_SerializesATypeOfTheHost(bool ticketDedup, bool emptySettings)
	{
		using AnsweringHandler handler = new(ANSWERED_ORDER);
		RefitSettings? settings = emptySettings ? new RefitSettings() : null;
		using ServiceProvider provider = Build(handler, builder => _ = ticketDedup
			? builder.AddITSMServiceNowTicketDedupActivities(settings: settings)
			: builder.AddITSMServiceNowTableApiActivities(settings: settings));
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT_KEY);

		using ApiResponse<HostOrder> response = await client.CreateAsync<HostOrder, HostOrder>("u_order", new HostOrder { Number = 1, Day = DayOfWeek.Monday }, cancellationToken: TestContext.Current.CancellationToken);

		if (emptySettings)
		{
			// Settings of the host are used as they are: enums stay numbers
			Assert.Equal("{\"number\":1,\"day\":1,\"any\":null}", handler.Sent);
			return;
		}

		Assert.Equal(SENT_ORDER, handler.Sent);
		Assert.Null(response.Error);
		Assert.Equal(5, response.Content?.Number);
		Assert.Equal(DayOfWeek.Friday, response.Content?.Day);
		Assert.Equal(6L, response.Content?.Any);
	}

	/// <summary>Verifies an import sends a value of a type of the host inside the record.</summary>
	[Fact]
	public async Task RegisteredImportClient_SerializesAValueOfTheHost()
	{
		using AnsweringHandler handler = new("{\"import_set\":\"IS1\",\"staging_table\":\"u_import\",\"result\":[]}");
		using ServiceProvider provider = Build(handler, static builder => _ = builder.AddITSMServiceNowImportApiActivities());
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(CLIENT_KEY);

		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync(
			"u_import",
			new Dictionary<string, object> { ["u_order"] = new HostOrder { Number = 1, Day = DayOfWeek.Monday } },
			TestContext.Current.CancellationToken);

		Assert.Equal("{\"u_order\":" + SENT_ORDER + "}", handler.Sent);
		Assert.Equal("IS1", response.Content?.ImportSet);
	}

	private static ServiceProvider Build(HttpMessageHandler handler, Action<IDurableTaskWorkerBuilder> register)
	{
		ServiceCollection services = new();
		_ = services.AddHttpClient(CLIENT_KEY, static client => client.BaseAddress = new Uri("https://example.service-now.com"))
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddDurableTaskWorker(register);
		return services.BuildServiceProvider();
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
