// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers the keys of user preferences and reading one from a request.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UiPreferenceKeyTests
{
	[Theory]
	[InlineData("workflow")]
	[InlineData("a")]
	[InlineData("7")]
	[InlineData("saved-filters-2")]
	[InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijkl")]
	public void ASegment_OfLowerCaseLettersDigitsAndSingleHyphens_IsAccepted(string segment)
	{
		UiPreferenceKey<int> key = new(segment, segment, PreferenceContext.Default.Int32);

		Assert.Equal(segment, key.Namespace);
		Assert.Equal(segment, key.Name);
		Assert.False(key.ServerVisible);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("Workflow")]
	[InlineData("work flow")]
	[InlineData("work.flow")]
	[InlineData("work_flow")]
	[InlineData("work=flow")]
	[InlineData("work;flow")]
	[InlineData("workflöw")]
	[InlineData("-workflow")]
	[InlineData("workflow-")]
	[InlineData("work--flow")]
	[InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklm")]
	public void AnyOtherSegment_IsRefused(string segment)
	{
		Assert.Equal("keyNamespace", Assert.Throws<ArgumentException>(() => new UiPreferenceKey<int>(segment, "name", PreferenceContext.Default.Int32)).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentException>(() => new UiPreferenceKey<int>("workflow", segment, PreferenceContext.Default.Int32)).ParamName);
	}

	[Fact]
	public void AMissingPart_IsRefused()
	{
		Assert.Throws<ArgumentNullException>(() => new UiPreferenceKey<int>(null!, "name", PreferenceContext.Default.Int32));
		Assert.Throws<ArgumentNullException>(() => new UiPreferenceKey<int>("workflow", null!, PreferenceContext.Default.Int32));
		Assert.Throws<ArgumentNullException>(() => new UiPreferenceKey<int>("workflow", "name", null!));
	}

	[Fact]
	public void TheCookieName_TellsEveryPairApart()
	{
		UiPreferenceKey<int> first = new("a-b", "c", PreferenceContext.Default.Int32, serverVisible: true);
		UiPreferenceKey<int> second = new("a", "b-c", PreferenceContext.Default.Int32, serverVisible: true);

		Assert.Equal("ui.pref.a-b.c", first.CookieName);
		Assert.Equal("ui.pref.a.b-c", second.CookieName);
		Assert.True(first.ServerVisible);
	}

	[Fact]
	public void ARequestThatSentTheCookie_GivesTheValue()
	{
		UiPreferenceKey<Filter> key = new("workflow", "filter", PreferenceContext.Default.Filter, serverVisible: true);
		SentCookies request = new("ui.pref.workflow.filter", """{"Status":"Failed","Take":20}""");

		Assert.Equal(new Filter("Failed", 20), request.GetPreference(key));
	}

	[Fact]
	public void ARequestWithoutTheCookie_GivesTheDefault()
	{
		SentCookies request = new("ui.pref.workflow.other", "5");

		Assert.Null(request.GetPreference(new UiPreferenceKey<Filter>("workflow", "filter", PreferenceContext.Default.Filter)));
		Assert.Equal(0, request.GetPreference(new UiPreferenceKey<int>("workflow", "take", PreferenceContext.Default.Int32)));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{")]
	[InlineData("\"text\"")]
	[InlineData("99999999999999999999")]
	public void ACookieThatCannotBeRead_GivesTheDefault(string value)
	{
		UiPreferenceKey<int> key = new("workflow", "take", PreferenceContext.Default.Int32, serverVisible: true);

		Assert.Equal(0, new SentCookies("ui.pref.workflow.take", value).GetPreference(key));
	}

	[JsonSerializable(typeof(int))]
	[JsonSerializable(typeof(Filter))]
	private sealed partial class PreferenceContext : JsonSerializerContext;

	private sealed record Filter(string Status, int Take);

	private sealed class SentCookies(string name, string value) : IUiRequestPreferences
	{
		public string? GetPreference(string requested) => string.Equals(requested, name, StringComparison.Ordinal) ? value : null;
	}
}
