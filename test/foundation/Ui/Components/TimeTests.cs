// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.JSInterop;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers the time components against a clock the test moves.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TimeTests : KitTestContext
{
	[Fact]
	public void LocalTime_ShowsTheInstantInTheGivenZoneWithItsOffset()
	{
		TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromMinutes(330), "test", "test");

		IRenderedComponent<LocalTime> time = Render<LocalTime>(parameters => parameters
			.Add(component => component.Value, new DateTimeOffset(2026, 1, 2, 10, 30, 0, TimeSpan.Zero))
			.Add(component => component.TimeZone, zone));

		IElement element = time.Find("time");
		Assert.Equal("2026-01-02 16:00:00 +05:30", element.TextContent);
		Assert.Equal("2026-01-02T10:30:00.0000000+00:00", element.GetAttribute("datetime"));
	}

	[Fact]
	public void LocalTime_WithoutAnInstant_ShowsThePlaceholder()
	{
		IRenderedComponent<LocalTime> time = Render<LocalTime>(parameters => parameters.Add(component => component.Placeholder, "never"));

		Assert.Empty(time.FindAll("time"));
		Assert.Contains("never", time.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void BrowserTimeZone_GivesItsZoneToTheTimesBelowIt()
	{
		JSInterop.SetupModule(SCRIPT_PATH).Setup<string?>("getTimeZone").SetResult("Asia/Kolkata");

		IRenderedComponent<BrowserTimeZone> scope = Render<BrowserTimeZone>(parameters => parameters
			.AddChildContent<LocalTime>(time => time.Add(component => component.Value, new DateTimeOffset(2026, 1, 2, 10, 30, 0, TimeSpan.Zero))));

		scope.WaitForAssertion(() => Assert.Equal("2026-01-02 16:00:00 +05:30", scope.Find("time").TextContent));
	}

	// The names a browser still reports for zones that have been renamed, which a system may know under the new name only.
	[Theory]
	[InlineData("Asia/Calcutta", "2026-01-02 16:00:00 +05:30")]
	[InlineData("Asia/Katmandu", "2026-01-02 16:15:00 +05:45")]
	[InlineData("Asia/Rangoon", "2026-01-02 17:00:00 +06:30")]
	[InlineData("Asia/Saigon", "2026-01-02 17:30:00 +07:00")]
	[InlineData("America/Buenos_Aires", "2026-01-02 07:30:00 -03:00")]
	public void BrowserTimeZone_UnderstandsAnOlderNameOfAZone(string reported, string shown)
	{
		JSInterop.SetupModule(SCRIPT_PATH).Setup<string?>("getTimeZone").SetResult(reported);

		IRenderedComponent<BrowserTimeZone> scope = Render<BrowserTimeZone>(parameters => parameters
			.AddChildContent<LocalTime>(time => time.Add(component => component.Value, new DateTimeOffset(2026, 1, 2, 10, 30, 0, TimeSpan.Zero))));

		scope.WaitForAssertion(() => Assert.Equal(shown, scope.Find("time").TextContent));
	}

	// The new name is what is found, whether or not the system also links the older one.
	[Theory]
	[InlineData("Africa/Asmera", "Africa/Asmara")]
	[InlineData("America/Buenos_Aires", "America/Argentina/Buenos_Aires")]
	[InlineData("America/Catamarca", "America/Argentina/Catamarca")]
	[InlineData("America/Cordoba", "America/Argentina/Cordoba")]
	[InlineData("America/Godthab", "America/Nuuk")]
	[InlineData("America/Indianapolis", "America/Indiana/Indianapolis")]
	[InlineData("America/Jujuy", "America/Argentina/Jujuy")]
	[InlineData("America/Louisville", "America/Kentucky/Louisville")]
	[InlineData("America/Mendoza", "America/Argentina/Mendoza")]
	[InlineData("Asia/Calcutta", "Asia/Kolkata")]
	[InlineData("Asia/Katmandu", "Asia/Kathmandu")]
	[InlineData("Asia/Rangoon", "Asia/Yangon")]
	[InlineData("Asia/Saigon", "Asia/Ho_Chi_Minh")]
	[InlineData("Atlantic/Faeroe", "Atlantic/Faroe")]
	[InlineData("Europe/Kiev", "Europe/Kyiv")]
	[InlineData("Pacific/Enderbury", "Pacific/Kanton")]
	[InlineData("Pacific/Ponape", "Pacific/Pohnpei")]
	[InlineData("Pacific/Truk", "Pacific/Chuuk")]
	[InlineData("Europe/Paris", "Europe/Paris")]
	public void AZoneNameOfABrowser_IsFoundUnderTheNameTheZoneHasNow(string reported, string current)
	{
		// The zone data of a system, that of Windows for one, may not know the new name yet; the reported one then answers.
		string expected = TimeZoneInfo.TryFindSystemTimeZoneById(current, out _) ? current : reported;

		Assert.True(BrowserZoneNames.TryFind(reported, out TimeZoneInfo? zone));
		Assert.Equal(expected, zone.Id);
	}

	[Fact]
	public void AZoneNameNobodyKnows_IsNotFound() => Assert.False(BrowserZoneNames.TryFind("Nowhere/Atall", out _));

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the module is what the component under test has to do.")]
	public async Task BrowserTimeZone_ReleasesItsScriptWhenTheZoneCannotBeRead()
	{
		RecordingModule module = new(failing: "getTimeZone");
		SetupImport(SCRIPT_PATH).SetResult(module);

		Render<BrowserTimeZone>();

		await module.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	public async Task RelativeTime_FollowsTheClock()
	{
		IRenderedComponent<RelativeTime> time = Render<RelativeTime>(parameters => parameters
			.Add(component => component.Value, Clock.GetUtcNow() - TimeSpan.FromSeconds(10)));
		Assert.Equal("just now", time.Find("time").TextContent);
		Assert.Equal("2026-01-02 09:59:50 +00:00", time.Find("time").GetAttribute("title"));

		Clock.Advance(TimeSpan.FromMinutes(2));
		await time.InvokeAsync(static () => { }).ConfigureAwait(true);

		await time.WaitForAssertionAsync(() => Assert.Equal("2 min ago", time.Find("time").TextContent)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(-90, "1 min ago")]
	[InlineData(-7200, "2 h ago")]
	[InlineData(-259200, "3 d ago")]
	[InlineData(600, "in 10 min")]
	public void RelativeTime_NamesTheDistance(int seconds, string expected)
	{
		IRenderedComponent<RelativeTime> time = Render<RelativeTime>(parameters => parameters
			.Add(component => component.Value, Clock.GetUtcNow() + TimeSpan.FromSeconds(seconds)));

		Assert.Equal(expected, time.Find("time").TextContent);
	}

	private ImportHandler SetupImport(string path)
	{
		ImportHandler import = new(path);
		JSInterop.AddInvocationHandler(import);

		return import;
	}

	// bUnit sets up a module only with its import already done, so the import gets a handler that waits for the test.
	private sealed class ImportHandler(string path) : JSRuntimeInvocationHandler<IJSObjectReference>(
		invocation => invocation.Identifier == "import" && Equals(invocation.Arguments[0], path),
		isCatchAllHandler: false);

	// Stands for a module of the script, and says when it was released.
	private sealed class RecordingModule(string? failing = null) : IJSObjectReference
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Released => _released.Task;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
			=> string.Equals(identifier, failing, StringComparison.Ordinal)
				? ValueTask.FromException<TValue>(new JSException($"'{identifier}' failed."))
				: ValueTask.FromResult<TValue>(default!);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync()
		{
			_released.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}
}
