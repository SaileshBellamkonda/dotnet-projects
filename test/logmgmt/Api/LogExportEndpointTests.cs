// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;

using GoldBull.LogMgmt.Api.Export;

namespace GoldBull.LogMgmt.Api;

/// <summary>The export route: who may call it, what leaves, what is recorded and where a later call goes on.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogExportEndpointTests
{
	private const string SCOPES = LogMgmtApiPolicyNames.READ + " " + LogMgmtApiPolicyNames.EXPORT;

	private static readonly Uri s_route = new("logmgmt/v1/exports", UriKind.Relative);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static LogExportRequest Request => new() { Destination = "siem", ReceivedFrom = LogApiHost.Start, ReceivedTo = LogApiHost.Start.AddDays(1) };

	[Fact]
	public async Task Export_SendsRedactedEntriesAndRecordsThemAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "first", exception: "boom");
		host.Exports.Entries[0].Record.Properties["password"] = "hunter2";
		Add(host, 2, "other", application: LogApiHost.SecondApplication);

		LogExportResponse response = await ExportAsync(host, Request).ConfigureAwait(true);

		Assert.Equal((1, false, null, null), (response.Sent, response.More, response.Cursor, response.Failure));
		LogExportEntry entry = Assert.Single(Assert.Single(host.Exporter.Batches));
		Assert.NotEqual("hunter2", entry.Record.Properties["password"]);
		Assert.Null(entry.Record.Exception);
		Assert.True(Assert.Single(host.Exports.Queries).ExcludeException);
		LogExportRecord record = Assert.Single(host.Exports.Records);
		Assert.Equal(("siem", 1, "alice", entry.ReceivedAt, entry.ReceivedAt), (record.Destination, record.EntryCount, record.Actor, record.ReceivedFrom, record.ReceivedTo));
		Assert.Equal([0, 1], host.Audits.Audits.Select(static audit => audit.RowCount));
		Assert.Contains("\"started\"", host.Audits.Audits[0].Filter, StringComparison.Ordinal);
		Assert.Contains("\"finished\"", host.Audits.Audits[1].Filter, StringComparison.Ordinal);
	}

	// Without any pattern: the value of a masked key is hidden wherever the entry repeats it.
	[Theory]
	[InlineData(SCOPES)]
	[InlineData(SCOPES + " " + LogMgmtApiPolicyNames.READ_SENSITIVE)]
	public async Task Export_MasksKeyValuesInTheMessageAndTheExceptionAsync(string scopes)
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "login with hunter2 failed", exception: "refused hunter2");
		host.Exports.Entries[0].Record.Properties["password"] = "hunter2";

		using HttpClient client = host.Client("alice", scopes, LogApiHost.FirstApplication);
		using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, Request, Token).ConfigureAwait(true);

		LogRecord sent = Assert.Single(Assert.Single(host.Exporter.Batches)).Record;
		Assert.Equal("login with *** failed", sent.Message);
		Assert.Equal("***", sent.Properties["password"]);
		Assert.Equal(scopes == SCOPES ? null : "refused ***", sent.Exception);
	}

	// The cursor passes an entry that is left out, so the audit keeps its id.
	[Fact]
	public async Task Export_EntriesLeftOut_AreNamedInTheAuditAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "huge");
		Add(host, 2, "small");
		Guid huge = host.Exports.Entries[0].Record.Id;
		host.Exporter.TooLarge.Add(huge);

		LogExportResponse response = await ExportAsync(host, Request).ConfigureAwait(true);

		Assert.Equal((1, huge), (response.Sent, Assert.Single(response.TooLarge)));
		Assert.Contains(huge.ToString(), host.Audits.Audits[^1].Filter, StringComparison.Ordinal);
		Assert.DoesNotContain("tooLarge", host.Audits.Audits[0].Filter, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(LogMgmtApiPolicyNames.READ)]
	[InlineData(LogMgmtApiPolicyNames.EXPORT)]
	public async Task Export_NeedsBothScopesAsync(string scopes)
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "m");

		using HttpClient client = host.Client("alice", scopes, LogApiHost.FirstApplication);
		using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, Request, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(host.Exporter.Batches);
	}

	[Fact]
	public async Task Export_Refusals_SendNothingAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		DateTimeOffset now = DateTimeOffset.UtcNow;
		LogExportRequest[] requests =
		[
			Request with { Destination = "elsewhere" },
			Request with { ReceivedFrom = null },
			Request with { ReceivedTo = LogApiHost.Start },
			Request with { ReceivedTo = LogApiHost.Start.AddDays(32) },
			Request with { ReceivedFrom = now.AddDays(-1), ReceivedTo = now.AddMinutes(-5) },
			Request with { MinimumLevel = "Loud" },
			Request with { Cursor = "nonsense" },
		];

		foreach (LogExportRequest request in requests)
		{
			using HttpClient client = host.Client("alice", SCOPES, LogApiHost.FirstApplication);
			using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, request, Token).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		}

		Assert.Empty(host.Exports.Queries);
		Assert.Empty(host.Audits.Audits);
	}

	[Fact]
	public async Task Export_AFailingBatch_GivesACursorThatLosesNothingAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		for (int second = 1; second <= 5; second++)
		{
			Add(host, second, "m" + second);
		}

		host.Exporter.BatchSize = 2;
		host.Exporter.FailingBatch = 1;

		LogExportResponse failed = await ExportAsync(host, Request).ConfigureAwait(true);
		host.Exporter.FailingBatch = -1;
		LogExportResponse rest = await ExportAsync(host, Request with { Cursor = failed.Cursor }).ConfigureAwait(true);

		Assert.Equal((2, true, "The receiver answered 400."), (failed.Sent, failed.More, failed.Failure));
		Assert.Equal((3, false), (rest.Sent, rest.More));
		Assert.Equal(["m1", "m2", "m3", "m4", "m5"], host.Exporter.Batches.SelectMany(static batch => batch).Select(static entry => entry.Record.Message));
	}

	[Fact]
	public async Task Export_ABatchThatCannotBeRecorded_StopsAndIsSentAgainAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "m");
		host.Exports.RecordFails = true;

		LogExportResponse response = await ExportAsync(host, Request).ConfigureAwait(true);

		Assert.Equal((0, true, null), (response.Sent, response.More, response.Cursor));
		Assert.NotNull(response.Failure);
	}

	[Fact]
	public async Task Export_ReachingTheBatchLimit_SaysThatMoreRemainsAsync()
	{
		LogApiHost host = await StartAsync(static options => options.Exports.MaximumBatches = 1).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "a");
		Add(host, 2, "b");
		host.Exporter.BatchSize = 1;
		host.Exporter.Rejected = 1;

		LogExportResponse first = await ExportAsync(host, Request).ConfigureAwait(true);
		LogExportResponse second = await ExportAsync(host, Request with { Cursor = first.Cursor }).ConfigureAwait(true);

		Assert.Equal((1, true), (first.Sent, first.More));
		Assert.Equal(1, Assert.Single(first.Rejections).Count);
		Assert.Equal(1, second.Sent);
		Assert.Equal(["a", "b"], host.Exporter.Batches.SelectMany(static batch => batch).Select(static entry => entry.Record.Message));
	}

	[Fact]
	public async Task Export_WithoutAnAudit_SendsNothingAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "m");
		host.Audits.Fails = true;

		using HttpClient client = host.Client("alice", SCOPES, LogApiHost.FirstApplication);
		using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, Request, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
		Assert.Empty(host.Exporter.Batches);
	}

	[Fact]
	public async Task Export_ASecondOneOfACaller_IsRefusedWhileTheFirstRunsAsync()
	{
		LogApiHost host = await StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		Add(host, 1, "m");
		host.Exporter.Blocked = new TaskCompletionSource();
		Task<LogExportResponse> first = ExportAsync(host, Request);
		while (host.Exports.Queries.Count == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token).ConfigureAwait(true);
		}

		using HttpClient client = host.Client("alice", SCOPES, LogApiHost.FirstApplication);
		using HttpResponseMessage second = await client.PostAsJsonAsync(s_route, Request, Token).ConfigureAwait(true);
		host.Exporter.Blocked.SetResult();

		Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
		Assert.Equal(1, (await first.ConfigureAwait(true)).Sent);
	}

	[Theory]
	[InlineData("ftp://collector/v1/logs", false)]
	[InlineData("http://collector/v1/logs", false)]
	[InlineData(null, false)]
	public async Task Start_AnAddressThatIsNotHttps_IsRefusedAsync(string? address, bool allowInsecure)
		=> await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(options => options.Exports.Destinations["siem"]
			= new LogExportDestination { Url = address is null ? null : new Uri(address), AllowInsecureHttp = allowInsecure }));

	[Fact]
	public async Task Route_WithoutExportServices_DoesNotExistAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);

		using HttpClient client = host.Client("alice", SCOPES, LogApiHost.FirstApplication);
		using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, Request, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	private static Task<LogApiHost> StartAsync(Action<LogMgmtApiOptions>? configure = null)
		=> LogApiHost.StartAsync(configure, registerExport: true);

	private static void Add(LogApiHost host, int second, string message, string? exception = null, Guid? application = null)
		=> host.Exports.Entries.Add(new LogExportEntry
		{
			Record = host.Add(message, second, exception, application),
			ReceivedAt = LogApiHost.Start.AddSeconds(second),
		});

	private static async Task<LogExportResponse> ExportAsync(LogApiHost host, LogExportRequest request)
	{
		using HttpClient client = host.Client("alice", SCOPES, LogApiHost.FirstApplication);
		using HttpResponseMessage response = await client.PostAsJsonAsync(s_route, request, Token).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return (await response.Content.ReadFromJsonAsync<LogExportResponse>(Token).ConfigureAwait(true))!;
	}
}
