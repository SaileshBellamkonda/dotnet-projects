// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using GoldBull.LogMgmt.Ui.Components;
using GoldBull.LogMgmt.Ui.Pages;

namespace GoldBull.LogMgmt.Ui;

/// <summary>The detail of an entry: every field as plain text, and the entries of its trace in the range that was searched.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogDetailTests : LogUiTestContext
{
	private static readonly DateTimeOffset _from = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

	private static readonly DateTimeOffset _to = new(2026, 3, 2, 0, 0, 0, TimeSpan.Zero);

	[Fact]
	public void Detail_Entry_ShowsEveryField()
	{
		IRenderedComponent<LogDetail> cut = Show(Entry("disk full") with
		{
			TraceId = "trace-1",
			SpanId = "span-1",
			Exception = "IOException: no space",
			Properties = new Dictionary<string, string> { ["host"] = "web-1" },
		});

		string shown = cut.Find("[data-testid=lm-detail]").TextContent;
		Assert.All(
			["disk full", "Error", "2026-03-01 11:00:00.125", "11111111-2222-3333-4444-555555555555", "trace-1", "span-1", "IOException: no space", "host", "web-1"],
			value => Assert.Contains(value, shown, StringComparison.Ordinal));
	}

	// Log text comes from whoever writes logs: none of it may become markup.
	[Fact]
	public void Detail_MarkupInAnEntry_IsShownAsText()
	{
		const string markup = "<img src=x onerror=alert(1)>";

		IRenderedComponent<LogDetail> cut = Show(Entry(markup) with
		{
			Exception = markup,
			TraceId = markup,
			Properties = new Dictionary<string, string> { [markup] = markup },
		});

		Assert.Empty(cut.FindAll("img"));
		Assert.Equal(markup, cut.Find("[data-testid=lm-detail-message]").TextContent);
		Assert.Equal(markup, cut.Find("[data-testid=lm-detail-exception]").TextContent);
		Assert.Equal(markup, cut.Find("[data-testid=lm-detail-property-key]").TextContent);
		Assert.Equal(markup, cut.Find("[data-testid=lm-detail-property-value]").TextContent);
	}

	[Fact]
	public void Detail_MaskedValuesAndNoException_AreShownAsTheApiSentThem()
	{
		IRenderedComponent<LogDetail> cut = Show(Entry("login with *** failed") with { Properties = new Dictionary<string, string> { ["password"] = "***" } });

		Assert.Equal("login with *** failed", cut.Find("[data-testid=lm-detail-message]").TextContent);
		Assert.Equal("***", cut.Find("[data-testid=lm-detail-property-value]").TextContent);
		Assert.Empty(cut.FindAll("[data-testid=lm-detail-exception]"));
		Assert.Empty(Api.Requests);
		Assert.Empty(cut.FindAll("[data-testid=lm-trace]"));
	}

	[Fact]
	public void Trace_Entry_IsAskedForInTheSameRangeAndShownOldestFirst()
	{
		Api.Answer(Page(null, ("second", "2026-03-01T11:00:02+00:00"), ("first", "2026-03-01T11:00:01+00:00")));

		IRenderedComponent<LogDetail> cut = Show(Entry("second") with { TraceId = "trace-1" });

		cut.WaitForAssertion(() => Assert.Equal(["first", "second"], Trace(cut)));
		JsonElement request = JsonElement.Parse(Assert.Single(Api.Requests).Body!);
		Assert.Equal(["from", "to", "traceId"], request.EnumerateObject().Select(static member => member.Name));
		Assert.Equal((_from, _to, "trace-1"), (request.GetProperty("from").GetDateTimeOffset(), request.GetProperty("to").GetDateTimeOffset(), request.GetProperty("traceId").GetString()));
	}

	[Fact]
	public void Trace_ChosenEntry_IsShownWithoutAskingAgain()
	{
		Api.Answer(Page(null, ("second", "2026-03-01T11:00:02+00:00"), ("first", "2026-03-01T11:00:01+00:00")));
		IRenderedComponent<LogDetail> cut = Show(Entry("second") with { TraceId = "trace-1" });
		cut.WaitForAssertion(() => Assert.Equal(2, Trace(cut).Length));

		cut.FindAll("[data-testid=lm-trace-entry]")[0].Click();

		Assert.Equal("first", cut.Find("[data-testid=lm-detail-message]").TextContent);
		Assert.Single(Api.Requests);
	}

	[Fact]
	public void Trace_WithACursor_CanBeReadFurther()
	{
		Api.Answer(Page("c1", ("second", "2026-03-01T11:00:02+00:00")));
		Api.Answer(Page(null, ("first", "2026-03-01T11:00:01+00:00")));
		IRenderedComponent<LogDetail> cut = Show(Entry("second") with { TraceId = "trace-1" });
		cut.WaitForAssertion(() => Assert.Equal(["second"], Trace(cut)));

		cut.Find("[data-testid=lm-trace-more]").Click();

		cut.WaitForAssertion(() => Assert.Equal(["first", "second"], Trace(cut)));
		Assert.Contains("\"cursor\":\"c1\"", Api.Requests[1].Body, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("[data-testid=lm-trace-more]"));
	}

	[Fact]
	public void Trace_Failing_SaysSoAndKeepsTheEntry()
	{
		Api.Answer("{}", HttpStatusCode.InternalServerError);

		IRenderedComponent<LogDetail> cut = Show(Entry("second") with { TraceId = "trace-1" });

		cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		Assert.Equal("second", cut.Find("[data-testid=lm-detail-message]").TextContent);
	}

	[Fact]
	public void Trace_UnreachableApi_SaysSo()
	{
		Api.Fail();

		IRenderedComponent<LogDetail> cut = Show(Entry("second") with { TraceId = "trace-1" });

		cut.WaitForAssertion(() => Assert.Contains("could not be reached", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Trace_OfAnEntryNoLongerShown_IsDroppedAsync()
	{
		TaskCompletionSource<(HttpStatusCode, string)> held = Api.Hold();
		Api.Answer(Page(null, ("newer", "2026-03-01T11:00:02+00:00")));
		IRenderedComponent<LogDetail> cut = Show(Entry("first") with { TraceId = "trace-1" });
		cut.WaitForAssertion(() => Assert.Contains("Reading the trace", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));

		cut.Render(parameters => parameters.Add(detail => detail.Entry, Entry("newer") with { TraceId = "trace-2" }));
		cut.WaitForAssertion(() => Assert.Equal(["newer"], Trace(cut)));
		await cut.InvokeAsync(() => held.SetResult((HttpStatusCode.OK, Page(null, ("older", "2026-03-01T11:00:01+00:00"))))).ConfigureAwait(true);

		Assert.Equal(["newer"], Trace(cut));
	}

	[Fact]
	public void SearchPage_ChosenResult_OpensItsDetailAndClosesAgain()
	{
		Api.Answer($$"""{"entries":[{{LogSearchPageTests.Entry("chosen")}}]}""");
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=lm-entry]")));

		cut.Find("[data-testid=lm-entry]").Click();
		cut.WaitForAssertion(() => Assert.Equal("chosen", cut.Find("[data-testid=lm-detail-message]").TextContent));
		cut.Find("[data-testid=lm-detail-close]").Click();

		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=lm-detail]")));
	}

	[Fact]
	public void Detail_RenderedAgainWithTheSameEntry_ReadsTheTraceOnce()
	{
		Api.Answer(Page(null, ("only", "2026-03-01T11:00:01+00:00")));
		LogEntryResponse entry = Entry("only") with { TraceId = "trace-1", SpanId = "span-1" };
		IRenderedComponent<LogDetail> cut = Show(entry);
		cut.WaitForAssertion(() => Assert.Single(Trace(cut)));

		cut.Render(parameters => parameters.Add(detail => detail.Entry, entry));

		Assert.Single(Api.Requests);
	}

	[Fact]
	public async Task Trace_AnsweredAfterTheDrawerClosed_IsDroppedAsync()
	{
		TaskCompletionSource<(HttpStatusCode, string)> held = Api.Hold();
		IRenderedComponent<LogDetail> cut = Show(Entry("first") with { TraceId = "trace-1" });
		cut.WaitForAssertion(() => Assert.Single(Api.Requests));

		await cut.InvokeAsync(cut.Instance.Dispose).ConfigureAwait(true);
		held.TrySetResult((HttpStatusCode.OK, Page(null, ("late", "2026-03-01T11:00:01+00:00"))));

		Assert.Empty(Trace(cut));
	}

	private static LogEntryResponse Entry(string message) => new()
	{
		Id = Guid.NewGuid(),
		ApplicationId = Guid.Parse("11111111-2222-3333-4444-555555555555"),
		Timestamp = new DateTimeOffset(2026, 3, 1, 11, 0, 0, 125, TimeSpan.Zero),
		Level = "Error",
		Message = message,
		Properties = new Dictionary<string, string>(),
	};

	private IRenderedComponent<LogDetail> Show(LogEntryResponse entry)
		=> Render<LogDetail>(parameters => parameters.Add(detail => detail.Entry, entry).Add(detail => detail.From, _from).Add(detail => detail.To, _to));

	private static string[] Trace(IRenderedComponent<LogDetail> cut)
		=> [.. cut.FindAll("[data-testid=lm-trace-message]").Select(static element => element.TextContent)];

	private static string Page(string? cursor, params (string Message, string Timestamp)[] entries)
		=> JsonSerializer.Serialize(new
		{
			entries = entries.Select(static (entry, index) => new
			{
				id = new Guid(entry.Message.Sum(static letter => letter), 0, 0, new byte[8]),
				applicationId = "11111111-2222-3333-4444-555555555555",
				timestamp = entry.Timestamp,
				level = "Error",
				message = entry.Message,
				properties = new Dictionary<string, string>(),
			}),
			nextCursor = cursor,
		});
}
