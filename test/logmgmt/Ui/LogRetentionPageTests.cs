// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using AngleSharp.Dom;

using GoldBull.LogMgmt.Ui.Pages;

namespace GoldBull.LogMgmt.Ui;

/// <summary>The holds and partitions page: what it shows, what it sends and what it asks before it sends.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogRetentionPageTests : LogUiTestContext
{
	private const string HOLD = """
		{"id":"11111111-2222-3333-4444-555555555555","from":"2026-01-01T00:00:00+00:00","to":"2026-02-01T00:00:00+00:00",
		"reason":"case 7","placedAt":"2026-02-03T00:00:00+00:00","placedBy":"alice"}
		""";

	private const string HOLDS = $"[{HOLD}]";

	private const string PARTITIONS = """
		[{"name":"logs_2026_01","from":"2026-01-01T00:00:00+00:00","to":"2026-02-01T00:00:00+00:00","sizeBytes":2097152,"held":true,"detached":false,"detachPending":false,"indexed":false},
		{"name":"logs_2026_02","from":"2026-02-01T00:00:00+00:00","to":"2026-03-01T00:00:00+00:00","sizeBytes":100,"held":false,"detached":true,"detachPending":false,"indexed":false},
		{"name":"logs_2026_03","from":"2026-03-01T00:00:00+00:00","to":"2026-04-01T00:00:00+00:00","sizeBytes":100,"held":false,"detached":false,"detachPending":false,"indexed":true}]
		""";

	[Fact]
	public void Open_ShowsHoldsAndPartitionsAndTheCommandForMissingIndexes()
	{
		IRenderedComponent<LogRetention> cut = Opened();

		Assert.Contains("case 7", cut.Find("[data-testid=lm-holds]").TextContent, StringComparison.Ordinal);
		IReadOnlyList<IElement> rows = cut.FindAll("[data-testid=lm-partition]");
		Assert.Equal(3, rows.Count);
		Assert.Contains("2.0 MB", rows[0].TextContent, StringComparison.Ordinal);
		Assert.Contains("Held", rows[0].TextContent, StringComparison.Ordinal);
		Assert.Contains("Not indexed", rows[0].TextContent, StringComparison.Ordinal);
		// A detached month is not searched, so it needs no index.
		Assert.Contains("Detached", rows[1].TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("Not indexed", rows[1].TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("Not indexed", rows[2].TextContent, StringComparison.Ordinal);
		Assert.Contains("goldbull-db index-logs --connection", cut.Find("[data-testid=lm-index-command]").TextContent, StringComparison.Ordinal);
		Assert.Equal(["/logmgmt/v1/holds", "/logmgmt/v1/partitions"], Api.Requests.Select(static request => request.Uri.AbsolutePath));
	}

	[Fact]
	public void Release_IsConfirmedWithAReasonBeforeItIsSent()
	{
		IRenderedComponent<LogRetention> cut = Opened();

		cut.Find("[data-testid=lm-release]").Click();

		Assert.Equal(2, Api.Requests.Count);
		Assert.True(cut.Find("[data-testid=lm-release-confirm]").HasAttribute("disabled"));

		cut.Find("[data-testid=lm-release-reason]").Input("case closed");
		Api.Answer(string.Empty, HttpStatusCode.NoContent);
		Api.Answer("[]");
		Api.Answer(PARTITIONS);
		cut.Find("[data-testid=lm-release-confirm]").Click();

		cut.WaitForAssertion(() => Assert.Equal(5, Api.Requests.Count));
		Assert.Equal(("POST", "/logmgmt/v1/holds/11111111-2222-3333-4444-555555555555/release"), (Api.Requests[2].Method, Api.Requests[2].Uri.AbsolutePath));
		Assert.Equal("""{"reason":"case closed"}""", Api.Requests[2].Body);
		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=lm-release]")));
	}

	[Fact]
	public void Release_UnreachableApi_AsksToCheckTheList()
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-release]").Click();
		cut.Find("[data-testid=lm-release-reason]").Input("case closed");
		Api.Fail();

		cut.Find("[data-testid=lm-release-confirm]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Check the list", cut.Find("[data-testid=lm-invalid]").TextContent, StringComparison.Ordinal));
		Assert.NotEmpty(cut.FindAll("[data-testid=lm-release]"));
	}

	[Fact]
	public void Release_Cancelled_SendsNothing()
	{
		IRenderedComponent<LogRetention> cut = Opened();

		cut.Find("[data-testid=lm-release]").Click();
		cut.Find("[data-testid=lm-release-cancel]").Click();

		Assert.Empty(cut.FindAll("[data-testid=lm-release-confirm]"));
		Assert.Equal(2, Api.Requests.Count);
	}

	[Fact]
	public void Place_SendsTheWholeDaysAndSaysWhichMonthsAreGone()
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-hold-from]").Input("2026-01-10");
		cut.Find("[data-testid=lm-hold-to]").Input("2026-01-31");
		cut.Find("[data-testid=lm-hold-reason]").Input("case 8");
		Api.Answer($$"""{"hold":{{HOLD}},"droppedMonths":["2025-12-01"],"detachedMonths":["2026-02-01"]}""");
		Api.Answer(HOLDS);
		Api.Answer(PARTITIONS);

		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal(5, Api.Requests.Count));
		Assert.Equal("""{"from":"2026-01-10T00:00:00+00:00","to":"2026-02-01T00:00:00+00:00","reason":"case 8"}""", Api.Requests[2].Body);
		cut.WaitForAssertion(() => Assert.Contains("2025-12", cut.Find("[data-testid=lm-placed]").TextContent, StringComparison.Ordinal));
		Assert.Contains("2026-02", cut.Find("[data-testid=lm-placed]").TextContent, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("", "2026-01-31", "", "case", "Enter the first and the last day.")]
	[InlineData("2026-02-01", "2026-01-31", "", "case", "The last day must not be before the first.")]
	[InlineData("2026-01-01", "2026-01-31", "nope", "case", "The application id is not a GUID.")]
	[InlineData("2026-01-01", "2026-01-31", "", " ", "Enter why the data is held.")]
	public void Place_InvalidInput_IsSaidAndNotSent(string from, string to, string application, string reason, string message)
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-hold-from]").Input(from);
		cut.Find("[data-testid=lm-hold-to]").Input(to);
		cut.Find("[data-testid=lm-hold-application]").Input(application);
		cut.Find("[data-testid=lm-hold-reason]").Input(reason);

		cut.Find("form").Submit();

		Assert.Equal(message, cut.Find("[data-testid=lm-invalid]").TextContent);
		Assert.Equal(2, Api.Requests.Count);
	}

	[Fact]
	public void Place_Refused_SaysWhy()
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-hold-from]").Input("2026-01-01");
		cut.Find("[data-testid=lm-hold-to]").Input("2026-01-31");
		cut.Find("[data-testid=lm-hold-reason]").Input("case");
		Api.Answer("""{"detail":"You may not hold the logs of this application."}""", HttpStatusCode.Forbidden);

		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal("You may not hold the logs of this application.", cut.Find("[data-testid=lm-invalid]").TextContent));
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public void Open_WithoutAccessOrRetention_OffersNothing(HttpStatusCode status)
	{
		Api.Answer("{}", status);

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();

		cut.WaitForAssertion(() => Assert.Single(Api.Requests));
		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("form")));
		Assert.Empty(cut.FindAll("[data-testid=lm-release]"));
	}

	[Fact]
	public void Open_WithoutAccessToThePartitions_StillOffersTheHolds()
	{
		Api.Answer(HOLDS);
		Api.Answer("{}", HttpStatusCode.Forbidden);

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=lm-release]")));
		Assert.NotEmpty(cut.FindAll("form"));
		Assert.Empty(cut.FindAll("[data-testid=lm-partition]"));
		Assert.Contains("all applications", cut.Find("[data-testid=lm-no-partitions]").TextContent, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.OK, "answered 500")]
	[InlineData(HttpStatusCode.OK, HttpStatusCode.InternalServerError, "answered 500")]
	[InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.OK, "")]
	public void Open_Failing_SaysSo(HttpStatusCode holds, HttpStatusCode partitions, string message)
	{
		Api.Answer(holds == HttpStatusCode.OK ? HOLDS : "{}", holds);
		Api.Answer(partitions == HttpStatusCode.OK ? PARTITIONS : "{}", partitions);

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();

		cut.WaitForAssertion(() => Assert.Contains(message, cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("form"));
	}

	[Fact]
	public void Open_UnreachableApi_OffersToTryAgain()
	{
		Api.Fail();
		Api.Answer("[]");
		Api.Answer(PARTITIONS);

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();
		cut.WaitForAssertion(() => Assert.Contains("could not be reached", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		cut.Find("[data-testid=ui-state] button").Click();

		cut.WaitForAssertion(() => Assert.Contains("No hold is in force.", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void Open_APartitionBeingDetached_SaysSo()
	{
		Api.Answer("[]");
		Api.Answer(PARTITIONS.Replace("\"detachPending\":false", "\"detachPending\":true", StringComparison.Ordinal));

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();

		cut.WaitForAssertion(() => Assert.Contains("Detach pending", cut.Find("[data-testid=lm-partition]").TextContent, StringComparison.Ordinal));
	}

	// What the API gives as the reason is shown when it can be read, and a plain sentence when it cannot.
	[Theory]
	[InlineData("""{"detail":"No."}""", "application/json", "No.")]
	[InlineData("""{"detail":1}""", "application/json", "The hold could not be released.")]
	[InlineData("[]", "application/json", "The hold could not be released.")]
	[InlineData("not json", "text/plain", "The hold could not be released.")]
	[InlineData("", "text/plain", "The hold could not be released.")]
	public void Release_Refused_SaysWhy(string body, string mediaType, string message)
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-release]").Click();
		cut.Find("[data-testid=lm-release-reason]").Input("done");
		Api.MediaType = mediaType;
		Api.Answer(body, HttpStatusCode.Conflict);
		TaskCompletionSource<(HttpStatusCode, string)> reload = Api.Hold();

		cut.Find("[data-testid=lm-release-confirm]").Click();

		cut.WaitForAssertion(() => Assert.Equal(4, Api.Requests.Count));
		cut.InvokeAsync(() => reload.SetResult((HttpStatusCode.OK, HOLDS)));
		cut.WaitForAssertion(() => Assert.Equal(message, cut.Find("[data-testid=lm-invalid]").TextContent));
	}

	[Theory]
	[InlineData("""{"detail":"No."}""", "application/json", "No.")]
	[InlineData("""{"detail":1}""", "application/json", "The hold could not be placed.")]
	[InlineData("[]", "application/json", "The hold could not be placed.")]
	[InlineData("not json", "text/plain", "The hold could not be placed.")]
	[InlineData("", "text/plain", "The hold could not be placed.")]
	public void Place_RefusedInAnyForm_SaysWhy(string body, string mediaType, string message)
	{
		IRenderedComponent<LogRetention> cut = Filled();
		Api.MediaType = mediaType;
		Api.Answer(body, HttpStatusCode.BadRequest);

		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal(message, cut.Find("[data-testid=lm-invalid]").TextContent));
	}

	[Fact]
	public void Place_UnreachableApi_AsksToCheckTheList()
	{
		IRenderedComponent<LogRetention> cut = Filled();
		Api.Fail();

		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Contains("Check the list", cut.Find("[data-testid=lm-invalid]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Form_ClearedFields_AreReadAsEmptyAsync()
	{
		IRenderedComponent<LogRetention> cut = Filled();
		await cut.Find("[data-testid=lm-release]").ClickAsync(new()).ConfigureAwait(true);

		foreach (IRenderedComponent<Lumeo.Input> input in cut.FindComponents<Lumeo.Input>())
		{
			await cut.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(null)).ConfigureAwait(true);
		}

		await cut.Find("form").SubmitAsync().ConfigureAwait(true);

		Assert.Equal("Enter the first and the last day.", cut.Find("[data-testid=lm-invalid]").TextContent);
		Assert.Equal(2, Api.Requests.Count);
	}

	private IRenderedComponent<LogRetention> Filled()
	{
		IRenderedComponent<LogRetention> cut = Opened();
		cut.Find("[data-testid=lm-hold-from]").Input("2026-01-01");
		cut.Find("[data-testid=lm-hold-to]").Input("2026-01-31");
		cut.Find("[data-testid=lm-hold-reason]").Input("case");

		return cut;
	}

	private IRenderedComponent<LogRetention> Opened()
	{
		Api.Answer(HOLDS);
		Api.Answer(PARTITIONS);

		IRenderedComponent<LogRetention> cut = Render<LogRetention>();
		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=lm-partition]")));

		return cut;
	}
}
