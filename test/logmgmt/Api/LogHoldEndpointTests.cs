// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;

namespace GoldBull.LogMgmt.Api;

/// <summary>The hold and partition routes.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogHoldEndpointTests
{
	private const string HOLDS = "/logmgmt/v1/holds";

	private const string SCOPES = LogMgmtApiPolicyNames.READ + " " + LogMgmtApiPolicyNames.HOLDS;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(LogMgmtApiPolicyNames.READ)]
	[InlineData(LogMgmtApiPolicyNames.HOLDS)]
	public async Task Routes_WithoutBothScopes_AreForbiddenAsync(string scopes)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(scopes: scopes);

		using HttpResponseMessage holds = await client.GetAsync(new Uri(HOLDS, UriKind.Relative), Token);
		using HttpResponseMessage partitions = await client.GetAsync(new Uri("/logmgmt/v1/partitions", UriKind.Relative), Token);
		using HttpResponseMessage placed = await client.PostAsJsonAsync(HOLDS, Request(LogApiHost.FirstApplication), Token);

		Assert.All([holds, partitions, placed], static response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
		Assert.Empty(host.Retention.Holds);
	}

	[Fact]
	public async Task Routes_WithoutARetentionStore_DoNotExistAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(registerRetention: false).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(scopes: SCOPES);

		using HttpResponseMessage response = await client.GetAsync(new Uri(HOLDS, UriKind.Relative), Token);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task Place_RecordsTheCallerAndNamesDroppedMonthsAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = Unrestricted(host);

		using HttpResponseMessage response = await client.PostAsJsonAsync(HOLDS, Request(LogApiHost.FirstApplication), Token);
		LogHoldPlacementResponse? placed = await response.Content.ReadFromJsonAsync<LogHoldPlacementResponse>(Token);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		LogLegalHold hold = Assert.Single(host.Retention.Holds);
		Assert.Equal(("alice", "case 7", LogApiHost.FirstApplication), (hold.PlacedBy, hold.Reason, hold.ApplicationId!.Value));
		Assert.Equal(hold.Id, placed!.Hold.Id);
		Assert.Equal([new DateOnly(2020, 1, 1)], placed.DroppedMonths);
	}

	// A hold keeps whole months of every application, so a caller who reads only some may not place one.
	[Theory]
	[InlineData("11111111-2222-3333-4444-555555555555")]
	[InlineData("22222222-2222-3333-4444-555555555555")]
	[InlineData(null)]
	public async Task Place_ByACallerWhoReadsOnlySomeApplications_IsForbiddenAsync(string? application)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(HOLDS, Request(application is null ? null : Guid.Parse(application)), Token);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(host.Retention.Holds);
	}

	[Theory]
	[InlineData("""{"from":"2026-01-01T00:00:00Z","to":"2026-02-01T00:00:00Z"}""")]
	[InlineData("""{"from":"2026-01-01T00:00:00Z","to":"2026-02-01T00:00:00Z","reason":" "}""")]
	[InlineData("""{"to":"2026-02-01T00:00:00Z","reason":"case"}""")]
	[InlineData("""{"from":"2026-01-01T00:00:00Z","reason":"case"}""")]
	[InlineData("""{"from":"2026-02-01T00:00:00Z","to":"2026-02-01T00:00:00Z","reason":"case"}""")]
	[InlineData("""{"applicationId":"00000000-0000-0000-0000-000000000000","from":"2026-01-01T00:00:00Z","to":"2026-02-01T00:00:00Z","reason":"case"}""")]
	public async Task Place_InvalidRequest_IsRefusedAsync(string body)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);
		using StringContent content = new(body, Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PostAsync(new Uri(HOLDS, UriKind.Relative), content, Token);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(host.Retention.Holds);
	}

	[Fact]
	public async Task Place_WhileRetentionRuns_AsksToTryAgainAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Retention.Busy = true;
		using HttpClient client = Unrestricted(host);

		using HttpResponseMessage response = await client.PostAsJsonAsync(HOLDS, Request(LogApiHost.FirstApplication), Token);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
	}

	[Theory]
	[InlineData(false, 1)]
	[InlineData(true, 3)]
	public async Task List_ShowsOnlyTheHoldsOfAllowedApplicationsAsync(bool unrestricted, int count)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		await PlaceAsync(host, LogApiHost.FirstApplication);
		await PlaceAsync(host, LogApiHost.SecondApplication);
		await PlaceAsync(host, null);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);
		if (unrestricted)
		{
			client.DefaultRequestHeaders.Remove(LogApiHost.APPLICATIONS_HEADER);
			client.DefaultRequestHeaders.Add(LogApiHost.APPLICATIONS_HEADER, "all");
		}

		LogHoldResponse[]? holds = await client.GetFromJsonAsync<LogHoldResponse[]>(HOLDS, Token);

		Assert.Equal(count, holds!.Length);
	}

	[Fact]
	public async Task Release_RecordsTheReleaserAndTheReasonOnceAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Guid id = await PlaceAsync(host, LogApiHost.FirstApplication);
		using HttpClient client = Unrestricted(host, "bob");
		LogHoldReleaseRequest request = new() { Reason = "closed" };

		using HttpResponseMessage released = await client.PostAsJsonAsync($"{HOLDS}/{id}/release", request, Token);
		using HttpResponseMessage again = await client.PostAsJsonAsync($"{HOLDS}/{id}/release", request, Token);

		Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.Conflict), (released.StatusCode, again.StatusCode));
		LogLegalHold hold = Assert.Single(host.Retention.Holds);
		Assert.Equal(("bob", "closed"), (hold.ReleasedBy, hold.ReleaseReason));
		LogHoldResponse[]? inForce = await client.GetFromJsonAsync<LogHoldResponse[]>(HOLDS, Token);
		LogHoldResponse[]? all = await client.GetFromJsonAsync<LogHoldResponse[]>($"{HOLDS}?includeReleased=true", Token);
		Assert.Empty(inForce!);
		Assert.Single(all!);
	}

	// The answer is the same for any id, so it tells nothing of the holds that exist.
	[Theory]
	[InlineData("11111111-2222-3333-4444-555555555555")]
	[InlineData("22222222-2222-3333-4444-555555555555")]
	[InlineData(null)]
	public async Task Release_ByACallerWhoReadsOnlySomeApplications_IsForbiddenAsync(string? application)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Guid id = await PlaceAsync(host, application is null ? null : Guid.Parse(application));
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync($"{HOLDS}/{id}/release", new LogHoldReleaseRequest { Reason = "x" }, Token);
		using HttpResponseMessage unknown = await client.PostAsJsonAsync($"{HOLDS}/{Guid.NewGuid()}/release", new LogHoldReleaseRequest { Reason = "x" }, Token);

		Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (response.StatusCode, unknown.StatusCode));
		Assert.Null(Assert.Single(host.Retention.Holds).ReleasedAt);
	}

	[Fact]
	public async Task Release_OfAnUnknownHold_IsNotFoundAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = Unrestricted(host);

		using HttpResponseMessage response = await client.PostAsJsonAsync($"{HOLDS}/{Guid.NewGuid()}/release", new LogHoldReleaseRequest { Reason = "x" }, Token);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task Release_WithoutAReason_IsRefusedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Guid id = await PlaceAsync(host, LogApiHost.FirstApplication);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync($"{HOLDS}/{id}/release", new LogHoldReleaseRequest(), Token);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task Holds_HaveNoDeleteRouteAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Guid id = await PlaceAsync(host, LogApiHost.FirstApplication);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.DeleteAsync(new Uri($"{HOLDS}/{id}", UriKind.Relative), Token);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Single(host.Retention.Holds);
	}

	// The list covers the months of every application.
	[Fact]
	public async Task Partitions_ForACallerWhoReadsOnlySomeApplications_AreForbiddenAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(scopes: SCOPES, applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.GetAsync(new Uri("/logmgmt/v1/partitions", UriKind.Relative), Token);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Fact]
	public async Task Partitions_AreReportedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Retention.Partitions.Add(new LogPartitionStatus
		{
			Name = "logs_2026_03",
			From = LogApiHost.Start,
			To = LogApiHost.Start.AddMonths(1),
			SizeBytes = 42,
			IsHeld = true,
			IsDetached = false,
			IsDetachPending = false,
			IsIndexed = true,
		});
		using HttpClient client = Unrestricted(host);

		LogPartitionResponse[]? partitions = await client.GetFromJsonAsync<LogPartitionResponse[]>("/logmgmt/v1/partitions", Token);

		LogPartitionResponse partition = Assert.Single(partitions!);
		Assert.True(partition is { Name: "logs_2026_03", SizeBytes: 42, Held: true, Detached: false, DetachPending: false, Indexed: true });
	}

	private static HttpClient Unrestricted(LogApiHost host, string subject = "alice")
	{
		HttpClient client = host.Client(subject, SCOPES);
		client.DefaultRequestHeaders.Remove(LogApiHost.APPLICATIONS_HEADER);
		client.DefaultRequestHeaders.Add(LogApiHost.APPLICATIONS_HEADER, "all");

		return client;
	}

	private static LogHoldRequest Request(Guid? application) => new()
	{
		ApplicationId = application,
		From = LogApiHost.Start,
		To = LogApiHost.Start.AddMonths(1),
		Reason = "case 7",
	};

	private static async Task<Guid> PlaceAsync(LogApiHost host, Guid? application)
		=> (await host.Retention.PlaceHoldAsync(application, LogApiHost.Start, LogApiHost.Start.AddMonths(1), "case", "alice", Token).ConfigureAwait(true)).Hold.Id;
}
