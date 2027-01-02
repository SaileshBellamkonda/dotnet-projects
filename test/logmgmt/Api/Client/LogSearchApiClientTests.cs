// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>The requests the client sends, the responses it reads, and that its contract types match the server's.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogSearchApiClientTests
{
	private const string ENTRY = """
		{"id":"11111111-2222-3333-4444-555555555555","applicationId":"22222222-2222-3333-4444-555555555555",
		"timestamp":"2026-03-01T00:00:01.123456+00:00","level":"Error","message":"disk full","properties":{"Host":"web-1"}}
		""";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("https://logs.example.com", "/logmgmt/v1/logs/search")]
	[InlineData("https://ops.example.com/_api/logs/", "/_api/logs/logmgmt/v1/logs/search")]
	public async Task SearchAsync_Request_IsPostedBelowTheBaseAddressAndTheResponseReadAsync(string baseAddress, string path)
	{
		using StubHandler stub = new($$"""{"entries":[{{ENTRY}}],"nextCursor":"next"}""");
		using ServiceProvider provider = Provider(stub, baseAddress);
		ILogSearchApiClient client = provider.GetRequiredService<ILogSearchApiClient>();
		LogSearchRequest request = new()
		{
			From = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
			To = new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero),
			Text = "disk",
			Properties = new Dictionary<string, string> { ["Host"] = "web-1" },
		};

		using ApiResponse<LogPageResponse> response = await client.SearchAsync(request, Token).ConfigureAwait(true);

		Assert.Equal((HttpMethod.Post, path), (stub.Method, stub.Uri!.AbsolutePath));
		Assert.Equal(
			"""{"from":"2026-03-01T00:00:00+00:00","to":"2026-03-02T00:00:00+00:00","text":"disk","properties":{"Host":"web-1"}}""",
			stub.Body);
		Assert.Equal("next", response.Content!.NextCursor);
		LogEntryResponse entry = Assert.Single(response.Content.Entries);
		Assert.Equal(("Error", "disk full", "web-1", null), (entry.Level, entry.Message, entry.Properties["Host"], entry.Exception));
	}

	[Fact]
	public async Task Create_OverAClientOfTheCaller_SerializesAsTheRegisteredOneDoesAsync()
	{
		using StubHandler stub = new("""{"entries":[]}""");
		using HttpClient httpClient = new(stub, disposeHandler: false) { BaseAddress = new Uri("https://logs.example.com") };

		using ApiResponse<LogPageResponse> response = await LogMgmtApiClientFactory.Create(httpClient)
			.SearchAsync(new LogSearchRequest { From = DateTimeOffset.UnixEpoch, To = DateTimeOffset.UnixEpoch.AddDays(1) }, Token)
			.ConfigureAwait(true);

		Assert.Equal("/logmgmt/v1/logs/search", stub.Uri!.AbsolutePath);
		Assert.Equal("""{"from":"1970-01-01T00:00:00+00:00","to":"1970-01-02T00:00:00+00:00"}""", stub.Body);
		Assert.Empty(response.Content!.Entries);
	}

	// The offset of the timestamp must arrive as written: an unescaped plus sign would read as a space.
	[Fact]
	public async Task GetAsync_Entry_IsAskedForByIdAndExactTimestampAsync()
	{
		using StubHandler stub = new(ENTRY);
		using ServiceProvider provider = Provider(stub, "https://logs.example.com");
		DateTimeOffset timestamp = new(2026, 3, 1, 2, 0, 1, TimeSpan.FromHours(2));
		timestamp = timestamp.AddTicks(1234560);

		using ApiResponse<LogEntryResponse> response = await provider.GetRequiredService<ILogSearchApiClient>()
			.GetAsync(Guid.Parse("11111111-2222-3333-4444-555555555555"), timestamp, Token).ConfigureAwait(true);

		Assert.Equal(HttpMethod.Get, stub.Method);
		Assert.Equal("/logmgmt/v1/logs/11111111-2222-3333-4444-555555555555", stub.Uri!.AbsolutePath);
		Assert.Equal("?timestamp=2026-03-01T02%3A00%3A01.1234560%2B02%3A00", stub.Uri.Query);
		Assert.Equal("disk full", response.Content!.Message);
	}

	[Theory]
	[InlineData(typeof(LogSearchRequest), typeof(Contracts.LogSearchRequest))]
	[InlineData(typeof(LogEntryResponse), typeof(Contracts.LogEntryResponse))]
	[InlineData(typeof(LogPageResponse), typeof(Contracts.LogPageResponse))]
	[InlineData(typeof(LogHoldRequest), typeof(Contracts.LogHoldRequest))]
	[InlineData(typeof(LogHoldReleaseRequest), typeof(Contracts.LogHoldReleaseRequest))]
	[InlineData(typeof(LogHoldResponse), typeof(Contracts.LogHoldResponse))]
	[InlineData(typeof(LogHoldPlacementResponse), typeof(Contracts.LogHoldPlacementResponse))]
	[InlineData(typeof(LogPartitionResponse), typeof(Contracts.LogPartitionResponse))]
	[InlineData(typeof(LogExportRequest), typeof(Contracts.LogExportRequest))]
	[InlineData(typeof(LogExportResponse), typeof(Contracts.LogExportResponse))]
	[InlineData(typeof(LogExportRejection), typeof(Contracts.LogExportRejection))]
	public void ContractTypes_Members_AreThoseOfTheServer(System.Type client, System.Type server)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(server);

		static string[] Names(System.Type type)
			=> [.. type.GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal)];

		Assert.Equal(Names(server), Names(client));
	}

	[Fact]
	public async Task HoldClient_Routes_AreThoseOfTheServerAsync()
	{
		using StubHandler stub = new("[]");
		using HttpClient httpClient = new(stub, disposeHandler: false) { BaseAddress = new Uri("https://logs.example.com") };
		ILogHoldApiClient client = LogMgmtApiClientFactory.CreateHoldClient(httpClient);
		Guid id = Guid.Parse("11111111-2222-3333-4444-555555555555");

		using ApiResponse<IReadOnlyList<LogHoldResponse>> holds = await client.ListHoldsAsync(true, Token).ConfigureAwait(true);
		Assert.Equal((HttpMethod.Get, "/logmgmt/v1/holds?includeReleased=True"), (stub.Method, stub.Uri!.PathAndQuery));
		using ApiResponse<IReadOnlyList<LogPartitionResponse>> partitions = await client.ListPartitionsAsync(Token).ConfigureAwait(true);
		Assert.Equal((HttpMethod.Get, "/logmgmt/v1/partitions"), (stub.Method, stub.Uri!.AbsolutePath));
		using IApiResponse released = await client.ReleaseHoldAsync(id, new LogHoldReleaseRequest { Reason = "closed" }, Token).ConfigureAwait(true);
		Assert.Equal((HttpMethod.Post, $"/logmgmt/v1/holds/{id}/release"), (stub.Method, stub.Uri!.AbsolutePath));
		Assert.Equal("""{"reason":"closed"}""", stub.Body);
	}

	[Fact]
	public async Task HoldClient_Place_SendsTheRequestAndReadsTheMonthsAsync()
	{
		using StubHandler stub = new("""
			{"hold":{"id":"11111111-2222-3333-4444-555555555555","from":"2026-01-01T00:00:00+00:00","to":"2026-02-01T00:00:00+00:00",
			"reason":"case","placedAt":"2026-03-01T00:00:00+00:00","placedBy":"alice"},"droppedMonths":["2026-01-01"],"detachedMonths":[]}
			""");
		using HttpClient httpClient = new(stub, disposeHandler: false) { BaseAddress = new Uri("https://logs.example.com") };

		using ApiResponse<LogHoldPlacementResponse> response = await LogMgmtApiClientFactory.CreateHoldClient(httpClient)
			.PlaceHoldAsync(new LogHoldRequest { From = DateTimeOffset.UnixEpoch, To = DateTimeOffset.UnixEpoch.AddDays(1), Reason = "case" }, Token)
			.ConfigureAwait(true);

		Assert.Equal("""{"from":"1970-01-01T00:00:00+00:00","to":"1970-01-02T00:00:00+00:00","reason":"case"}""", stub.Body);
		Assert.Equal([new DateOnly(2026, 1, 1)], response.Content!.DroppedMonths);
	}

	[Fact]
	public async Task HoldClient_Registered_IsConfiguredAndReadsTheHoldsAsync()
	{
		using StubHandler stub = new("[]");
		ServiceCollection services = new();
		services.AddLogMgmtHoldApiClient(new Uri("https://logs.example.com"), static client => client.DefaultRequestHeaders.Add("X-Configured", "yes"))
			.ConfigurePrimaryHttpMessageHandler(() => stub);
		using ServiceProvider provider = services.BuildServiceProvider();

		using ApiResponse<IReadOnlyList<LogHoldResponse>> response = await provider.GetRequiredService<ILogHoldApiClient>()
			.ListHoldsAsync(cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal((HttpMethod.Get, "/logmgmt/v1/holds", "yes"), (stub.Method, stub.Uri!.AbsolutePath, stub.Configured));
		Assert.Empty(response.Content!);
	}

	[Fact]
	public async Task ExportClient_Registered_IsConfiguredAndReadsTheRunAsync()
	{
		using StubHandler stub = new("""{"sent":2,"rejections":[],"tooLarge":[],"more":false}""");
		ServiceCollection services = new();
		services.AddLogMgmtExportApiClient(new Uri("https://logs.example.com"), static client => client.DefaultRequestHeaders.Add("X-Configured", "yes"))
			.ConfigurePrimaryHttpMessageHandler(() => stub);
		using ServiceProvider provider = services.BuildServiceProvider();

		using ApiResponse<LogExportResponse> response = await provider.GetRequiredService<ILogExportApiClient>()
			.ExportAsync(new LogExportRequest { Destination = "siem" }, Token).ConfigureAwait(true);

		Assert.Equal((HttpMethod.Post, "/logmgmt/v1/exports", "yes"), (stub.Method, stub.Uri!.AbsolutePath, stub.Configured));
		Assert.Equal((2, false), (response.Content!.Sent, response.Content.More));
		Assert.Empty(response.Content.Rejections);
		Assert.Empty(response.Content.TooLarge);
		Assert.Null(response.Content.Cursor);
		Assert.Null(response.Content.Failure);
	}

	[Fact]
	public async Task SearchClient_Registered_AppliesTheHostConfigurationAsync()
	{
		using StubHandler stub = new("""{"entries":[]}""");
		ServiceCollection services = new();
		services.AddLogMgmtApiClient(new Uri("https://logs.example.com"), static client => client.DefaultRequestHeaders.Add("X-Configured", "yes"))
			.ConfigurePrimaryHttpMessageHandler(() => stub);
		using ServiceProvider provider = services.BuildServiceProvider();

		using ApiResponse<LogPageResponse> response = await provider.GetRequiredService<ILogSearchApiClient>()
			.SearchAsync(new LogSearchRequest { From = DateTimeOffset.UnixEpoch, To = DateTimeOffset.UnixEpoch.AddDays(1) }, Token).ConfigureAwait(true);

		Assert.Equal("yes", stub.Configured);
	}

	[Fact]
	public async Task Factory_MakesEveryClientOverAGivenHttpClientAsync()
	{
		using StubHandler stub = new("[]");
		using HttpClient http = new(stub, disposeHandler: false) { BaseAddress = new Uri("https://logs.example.com") };

		using ApiResponse<IReadOnlyList<LogHoldResponse>> holds = await LogMgmtApiClientFactory.CreateHoldClient(http)
			.ListHoldsAsync(includeReleased: true, Token).ConfigureAwait(true);

		Assert.Equal("?includeReleased=True", stub.Uri!.Query, ignoreCase: true);
		Assert.NotNull(LogMgmtApiClientFactory.Create(http));
		Assert.NotNull(LogMgmtApiClientFactory.CreateExportClient(http));
	}

	private static ServiceProvider Provider(StubHandler stub, string baseAddress)
	{
		ServiceCollection services = new();
		services.AddLogMgmtApiClient(new Uri(baseAddress)).ConfigurePrimaryHttpMessageHandler(() => stub);

		return services.BuildServiceProvider();
	}

	private sealed class StubHandler(string response) : HttpMessageHandler
	{
		public HttpMethod? Method { get; private set; }

		public Uri? Uri { get; private set; }

		public string? Body { get; private set; }

		public string? Configured { get; private set; }

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Method = request.Method;
			Uri = request.RequestUri;
			Configured = request.Headers.TryGetValues("X-Configured", out IEnumerable<string>? values) ? string.Join(',', values) : null;
			Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

			return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
		}
	}
}
