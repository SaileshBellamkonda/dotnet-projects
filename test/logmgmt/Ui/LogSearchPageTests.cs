// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using AngleSharp.Dom;

using GoldBull.LogMgmt.Ui.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Ui;

/// <summary>The search page: what it asks the API, what it keeps in its address, how it pages and what it says.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogSearchPageTests : LogUiTestContext
{
	private const string APPLICATION = "11111111-2222-3333-4444-555555555555";

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Fact]
	public void Open_WithoutAnAddressQuery_SearchesTheLastDay()
	{
		Api.Answer(Page(null, "started"));

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Equal(["started"], Messages(cut)));
		JsonElement request = Body(0);
		Assert.Equal(new DateTimeOffset(2026, 3, 1, 12, 1, 0, TimeSpan.Zero), request.GetProperty("from").GetDateTimeOffset());
		Assert.Equal(new DateTimeOffset(2026, 3, 2, 12, 1, 0, TimeSpan.Zero), request.GetProperty("to").GetDateTimeOffset());
		Assert.Equal(["from", "to"], request.EnumerateObject().Select(static member => member.Name));
		Assert.Equal("2026-03-01T12:01:00", Field(cut, "from").GetAttribute("value"));
	}

	[Fact]
	public void Open_WithAnAddressQuery_FillsTheFiltersAndSearchesThem()
	{
		Navigation.NavigateTo($"logs?from=2026-02-01T00%3A00%3A00&to=2026-02-02T00%3A00%3A00&app={APPLICATION}&level=Error&trace=abc");

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Single(Api.Requests));
		JsonElement request = Body(0);
		Assert.Equal(("Error", "abc", APPLICATION), (request.GetProperty("minimumLevel").GetString(), request.GetProperty("traceId").GetString(), request.GetProperty("applicationIds")[0].GetString()));
		Assert.Equal(new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero), request.GetProperty("from").GetDateTimeOffset());
		Assert.Equal("abc", Field(cut, "trace").GetAttribute("value"));
		Assert.Equal(APPLICATION, Field(cut, "applications").GetAttribute("value"));
	}

	[Fact]
	public void Search_Filters_AreSentAndKeptInTheAddressWithoutTheTextAndThePropertyValues()
	{
		IRenderedComponent<LogSearch> cut = Opened();

		Field(cut, "applications").Input($"{APPLICATION}, 22222222-2222-3333-4444-555555555555");
		Field(cut, "trace").Input("abc");
		Field(cut, "text").Input("secretword");
		Field(cut, "properties").Input("host=web-1\n user = a=b ");
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal(2, Api.Requests.Count));
		JsonElement request = Body(1);
		Assert.Equal("secretword", request.GetProperty("text").GetString());
		Assert.Equal(2, request.GetProperty("applicationIds").GetArrayLength());
		Assert.Equal("""{"host":"web-1","user":"a=b"}""", request.GetProperty("properties").GetRawText());
		string address = Uri.UnescapeDataString(new Uri(Navigation.Uri).Query);
		Assert.Contains("trace=abc", address, StringComparison.Ordinal);
		Assert.Contains($"app={APPLICATION},22222222", address, StringComparison.Ordinal);
		Assert.Contains("from=2026-03-01T12:01:00", address, StringComparison.Ordinal);
		Assert.DoesNotContain("secretword", address, StringComparison.Ordinal);
		Assert.DoesNotContain("web-1", address, StringComparison.Ordinal);
		Assert.DoesNotContain("host", address, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("from", "", "Enter the start and the end of the time range.")]
	[InlineData("to", "2026-01-01T00:00:00", "The end of the time range must be after its start.")]
	[InlineData("applications", "not-an-id", "An application id is not a GUID.")]
	[InlineData("properties", "host", "Write each property as key=value on a line of its own.")]
	[InlineData("properties", "a=1\na=2", "A property is named twice.")]
	[InlineData("properties", "a=1\nb=1\nc=1\nd=1\ne=1\nf=1\ng=1\nh=1\ni=1", "At most 8 properties can be searched.")]
	public void Search_InvalidFilter_IsSaidAndNotSent(string field, string value, string message)
	{
		IRenderedComponent<LogSearch> cut = Opened();

		Field(cut, field).Input(value);
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Contains(message, cut.Find("[data-testid=lm-invalid]").TextContent, StringComparison.Ordinal));
		Assert.Single(Api.Requests);
	}

	[Fact]
	public async Task Search_Waiting_ShowsThatItIsLoadingAsync()
	{
		TaskCompletionSource<(HttpStatusCode, string)> held = Api.Hold();

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains("Searching", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		await cut.InvokeAsync(() => held.SetResult((HttpStatusCode.OK, Page(null)))).ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Contains("No entries match", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=lm-more]"));
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest, "The time range is longer than 7 days.")]
	[InlineData(HttpStatusCode.Unauthorized, "Sign in again")]
	[InlineData(HttpStatusCode.Forbidden, "Access denied")]
	[InlineData(HttpStatusCode.InternalServerError, "The log API answered 500.")]
	public void Search_Refused_SaysWhy(HttpStatusCode status, string message)
	{
		Api.Answer("""{"status":400,"detail":"The time range is longer than 7 days."}""", status);

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains(message, cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("[]")]
	[InlineData("""{"detail":5}""")]
	public void Search_RefusedWithoutADetail_SaysThatItWasRefused(string body)
	{
		Api.Answer(body, HttpStatusCode.BadRequest);

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains("The log API refused the search.", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void Search_UnreachableApi_SaysSo()
	{
		Api.Fail();

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains("could not be reached", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Dispose_WhileSearching_CancelsTheSearchAsync()
	{
		TaskCompletionSource<(HttpStatusCode, string)> held = Api.Hold();
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Single(Api.Requests));

		await DisposeComponentsAsync().ConfigureAwait(true);

		Assert.True(Api.LastCancellation.IsCancellationRequested);
		held.TrySetResult((HttpStatusCode.OK, Page(null)));
	}

	[Fact]
	public void Retry_AfterAnError_SearchesAgain()
	{
		Api.Answer("{}", HttpStatusCode.InternalServerError);
		Api.Answer(Page(null, "back"));
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));

		cut.FindAll("button").Single(static button => button.TextContent.Contains("Retry", StringComparison.OrdinalIgnoreCase) || button.TextContent.Contains("Try again", StringComparison.OrdinalIgnoreCase)).Click();

		cut.WaitForAssertion(() => Assert.Equal(["back"], Messages(cut)));
	}

	[Fact]
	public void More_WithACursor_AsksTheSameSearchForTheNextPage()
	{
		Api.Answer(Page("c1", "one"));
		Api.Answer(Page(null, "two"));
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Equal(["one"], Messages(cut)));

		// An edit that was not searched does not change the pages of the search that is shown.
		Field(cut, "trace").Input("other");
		Clock.Now = Clock.Now.AddHours(1);
		cut.Find("[data-testid=lm-more]").Click();

		cut.WaitForAssertion(() => Assert.Equal(["one", "two"], Messages(cut)));
		JsonElement next = Body(1);
		Assert.Equal("c1", next.GetProperty("cursor").GetString());
		Assert.Equal(Body(0).GetProperty("from").GetString(), next.GetProperty("from").GetString());
		Assert.False(next.TryGetProperty("traceId", out _));
		Assert.Empty(cut.FindAll("[data-testid=lm-more]"));
	}

	// A text search over redacted messages can return nothing and still have more to examine.
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void Results_ShortPageWithACursor_SayThatMoreCanBeSearched(int entries)
	{
		Api.Answer(Page("c1", [.. Enumerable.Repeat("found", entries)]));

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains("not searched to its end", cut.Find("[data-testid=lm-partial]").TextContent, StringComparison.Ordinal));
		Assert.Equal("Search further", cut.Find("[data-testid=lm-more]").TextContent.Trim());
		Assert.DoesNotContain("No entries match", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void More_Failing_KeepsTheEntriesAndTheCursor()
	{
		Api.Answer(Page("c1", "one"));
		Api.Answer("{}", HttpStatusCode.InternalServerError);
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Equal(["one"], Messages(cut)));

		cut.Find("[data-testid=lm-more]").Click();

		cut.WaitForAssertion(() => Assert.Contains("500", cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
		Assert.Equal(["one"], Messages(cut));
		Assert.NotEmpty(cut.FindAll("[data-testid=lm-more]"));
	}

	[Fact]
	public async Task Search_AnswerOfAnOlderSearch_IsDroppedAsync()
	{
		TaskCompletionSource<(HttpStatusCode, string)> held = Api.Hold();
		Api.Answer(Page(null, "newer"));
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Single(Api.Requests));

		await cut.Find("form").SubmitAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Equal(["newer"], Messages(cut)));
		await cut.InvokeAsync(() => held.TrySetResult((HttpStatusCode.OK, Page(null, "older")))).ConfigureAwait(true);

		Assert.Equal(["newer"], Messages(cut));
	}

	[Theory]
	[InlineData("""{"detail":"Too wide."}""", "application/json", "Too wide.")]
	[InlineData("""{"detail":1}""", "application/json", "The log API refused the search.")]
	[InlineData("[]", "application/json", "The log API refused the search.")]
	[InlineData("not json", "text/plain", "The log API refused the search.")]
	[InlineData("", "text/plain", "The log API refused the search.")]
	public void Search_RefusedInAnyForm_SaysWhy(string body, string mediaType, string message)
	{
		Api.MediaType = mediaType;
		Api.Answer(body, HttpStatusCode.BadRequest);

		IRenderedComponent<LogSearch> cut = Render<LogSearch>();

		cut.WaitForAssertion(() => Assert.Contains(message, cut.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Filters_Cleared_AreReadAsEmptyAsync()
	{
		IRenderedComponent<LogSearch> cut = Opened();

		foreach (IRenderedComponent<Lumeo.Input> input in cut.FindComponents<Lumeo.Input>())
		{
			await cut.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(null)).ConfigureAwait(true);
		}

		await cut.InvokeAsync(() => cut.FindComponent<Lumeo.Textarea>().Instance.ValueChanged.InvokeAsync(null)).ConfigureAwait(true);
		await cut.InvokeAsync(() => cut.FindComponent<Lumeo.Select>().Instance.ValueChanged.InvokeAsync(null)).ConfigureAwait(true);

		Assert.All(cut.FindAll("input[data-testid^=lm-]"), static input => Assert.True(string.IsNullOrEmpty(input.GetAttribute("value"))));
	}

	[Fact]
	public void Open_WithAnEmptyAddressFilter_KeepsTheDefaults()
	{
		Navigation.NavigateTo("logs?level=Loud");

		IRenderedComponent<LogSearch> cut = Opened();

		Assert.DoesNotContain("minimumLevel", Api.Requests[0].Body, StringComparison.Ordinal);
		cut.Find("[data-testid=lm-from]").Input("2026-03-01T00:00:00");
	}

	private IRenderedComponent<LogSearch> Opened()
	{
		IRenderedComponent<LogSearch> cut = Render<LogSearch>();
		cut.WaitForAssertion(() => Assert.Contains("No entries match", cut.Markup, StringComparison.Ordinal));

		return cut;
	}

	private JsonElement Body(int request) => JsonElement.Parse(Api.Requests[request].Body!);

	private static IElement Field(IRenderedComponent<LogSearch> cut, string name) => cut.Find($"[data-testid=lm-{name}]");

	private static string[] Messages(IRenderedComponent<LogSearch> cut)
		=> [.. cut.FindAll("[data-testid=lm-entry-message]").Select(static element => element.TextContent)];

	internal static string Entry(string message, int number = 1) => JsonSerializer.Serialize(new
	{
		id = new Guid(number, 0, 0, new byte[8]),
		applicationId = APPLICATION,
		timestamp = "2026-03-02T11:00:00.125+00:00",
		level = "Error",
		message,
		properties = new Dictionary<string, string>(),
	});

	private static string Page(string? cursor, params string[] messages)
		=> $$"""{"entries":[{{string.Join(',', messages.Select(static message => Entry(message, message.Sum(static letter => letter))))}}]{{(cursor is null ? string.Empty : $",\"nextCursor\":\"{cursor}\"")}}}""";
}
