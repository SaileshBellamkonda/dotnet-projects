// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers the page header, status chip, key-value grid, stat tile, copy button, machine text and one-time secret.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DisplayTests : KitTestContext
{
	[Fact]
	public void PageHeader_RendersTheOnlyHeadingOfThePage()
	{
		IRenderedComponent<PageHeader> header = Render<PageHeader>(parameters => parameters
			.Add(component => component.Title, "Instances")
			.Add(component => component.Description, "Every run")
			.Add(component => component.BackHref, "workflows")
			.Add(component => component.Actions, "<button>Start</button>"));

		Assert.Equal("Instances", Assert.Single(header.FindAll("h1")).TextContent.Trim());
		Assert.Equal("workflows", header.Find("[data-testid=page-header-back]").GetAttribute("href"));
		Assert.Contains("Back", header.Find("[data-testid=page-header-back]").TextContent, StringComparison.Ordinal);
		Assert.Equal("Every run", header.Find("[data-testid=page-header-description]").TextContent);
		Assert.Equal("Start", header.Find(".ui-page-header-actions button").TextContent);
	}

	[Theory]
	[InlineData(UiTone.Success, UiIcons.SUCCESS, "ui-tone-success")]
	[InlineData(UiTone.Error, UiIcons.FAILURE, "ui-tone-error")]
	[InlineData(UiTone.Warning, UiIcons.WARNING, "ui-tone-warning")]
	[InlineData(UiTone.Info, UiIcons.INFO, "ui-tone-info")]
	[InlineData(UiTone.Primary, UiIcons.ACTIVE, "ui-tone-primary")]
	[InlineData(UiTone.Secondary, UiIcons.PAUSED, "ui-tone-secondary")]
	[InlineData(UiTone.Default, UiIcons.NEUTRAL, "ui-tone-default")]
	public void StatusChip_ShowsTheIconOfItsToneAndTheLabel(UiTone tone, string icon, string toneClass)
	{
		IRenderedComponent<StatusChip> chip = Render<StatusChip>(parameters => parameters
			.Add(component => component.Label, "Completed")
			.Add(component => component.Tone, tone));

		IElement glyph = chip.Find("[data-testid=status-chip] svg");
		Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
		Assert.Contains(toneClass, glyph.ClassList);
		Assert.Equal(GlyphOf(icon), glyph.InnerHtml);
		Assert.Equal("Completed", chip.Find("[data-testid=status-chip]").TextContent.Trim());
	}

	[Theory]
	[InlineData(UiIcons.STATUS_FAILED, UiIcons.STATUS_FAILED)]
	[InlineData("<path d=\"M0 0h24v24H0z\"/>", UiIcons.SUCCESS)]
	public void StatusChip_ShowsTheGivenIconAndNeverNone(string given, string shown)
	{
		IRenderedComponent<StatusChip> chip = Render<StatusChip>(parameters => parameters
			.Add(component => component.Label, "Completed")
			.Add(component => component.Tone, UiTone.Success)
			.Add(component => component.Icon, given));

		Assert.Equal(GlyphOf(shown), chip.Find("svg").InnerHtml);
	}

	[Fact]
	public void StatusChip_Serious_IsMarkedForTheThemeColour()
	{
		IRenderedComponent<StatusChip> chip = Render<StatusChip>(parameters => parameters
			.Add(component => component.Label, "Degraded")
			.Add(component => component.Tone, UiTone.Error)
			.Add(component => component.Serious, true));

		Assert.Contains("ui-status-chip--serious", chip.Find("[data-testid=status-chip]").ClassList);
		Assert.DoesNotContain("ui-tone-error", chip.Find("svg").ClassList);
		Assert.Equal(GlyphOf(UiIcons.WARNING), chip.Find("svg").InnerHtml);
	}

	[Fact]
	public void KeyValueGrid_PairsEveryLabelWithItsValue()
	{
		IReadOnlyList<KeyValueItem> items =
		[
			new("Instance", "abc") { Monospace = true, Copyable = true },
			new("Parent"),
		];

		IRenderedComponent<KeyValueGrid> grid = Render<KeyValueGrid>(parameters => parameters.Add(component => component.Items, items));

		Assert.Equal(["Instance", "Parent"], grid.FindAll("dl dt").Select(term => term.TextContent));
		Assert.Equal("abc", grid.Find("dd .ui-mono").TextContent);
		Assert.Equal("—", grid.FindAll("dd")[1].TextContent.Trim());
		Assert.Equal("Copy Instance", Assert.Single(grid.FindAll("button")).GetAttribute("aria-label"));
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("instances", true)]
	public void StatTile_IsALinkOnlyWithATarget(string? href, bool link)
	{
		IRenderedComponent<StatTile> tile = Render<StatTile>(parameters => parameters
			.Add(component => component.Label, "Running")
			.Add(component => component.Value, "12")
			.Add(component => component.Hint, "Today")
			.Add(component => component.Href, href));

		IElement content = link ? Assert.Single(tile.FindAll("a")) : tile.Find("[data-testid=stat-tile]");
		Assert.All(["Running", "12", "Today"], text => Assert.Contains(text, content.TextContent, StringComparison.Ordinal));
		Assert.Equal(link ? href : null, content.GetAttribute("href"));
		Assert.Equal(link ? 1 : 0, tile.FindAll("a").Count);
		Assert.Empty(tile.FindAll("svg"));
	}

	[Theory]
	[InlineData(false, null, "—")]
	[InlineData(true, "12", "…")]
	public void StatTile_WithoutANumber_SaysSo(bool loading, string? value, string shown)
	{
		IRenderedComponent<StatTile> tile = Render<StatTile>(parameters => parameters
			.Add(component => component.Label, "Running")
			.Add(component => component.Value, value)
			.Add(component => component.Loading, loading)
			.Add(component => component.Icon, UiIcons.WARNING)
			.Add(component => component.Tone, UiTone.Warning));

		Assert.Contains(shown, tile.Find("[data-testid=stat-tile]").TextContent, StringComparison.Ordinal);
		IElement glyph = tile.Find("svg");
		Assert.Contains("ui-tone-warning", glyph.ClassList);
		Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
	}

	[Fact]
	public void MonoText_UsesTheFixedWidthClass()
	{
		IRenderedComponent<MonoText> text = Render<MonoText>(parameters => parameters.Add(component => component.Value, "id-1"));

		Assert.Equal("id-1", text.Find(".ui-mono").TextContent);
		Assert.Empty(text.FindAll("button"));
	}

	[Fact]
	public async Task CopyButton_CopiesAndSaysSoForAMoment()
	{
		IRenderedComponent<CopyButton> copy = Render<CopyButton>(parameters => parameters.Add(component => component.Value, "token"));

		Assert.Equal("Copy", copy.Find("[data-testid=copy-button]").GetAttribute("aria-label"));
		Assert.Equal("Copy", copy.Find("[data-testid=copy-button]").GetAttribute("title"));
		Assert.Equal(GlyphOf(UiIcons.COPY), copy.Find("[data-testid=copy-button] svg").InnerHtml);

		await copy.Find("[data-testid=copy-button]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Assert.Equal(GlyphOf(UiIcons.CHECK), copy.Find("[data-testid=copy-button] svg").InnerHtml);

		Assert.Equal("token", Assert.Single(JSInterop.Invocations[CLIPBOARD_WRITE]).Arguments[0]);
		Assert.Equal("Copied.", copy.Find("[role=status]").TextContent);

		Clock.Advance(TimeSpan.FromSeconds(2));
		await copy.InvokeAsync(static () => { }).ConfigureAwait(true);
		await copy.WaitForAssertionAsync(() => Assert.Empty(copy.Find("[role=status]").TextContent)).ConfigureAwait(true);
	}

	[Fact]
	public void CopyButton_WhenTheBrowserRefuses_SaysSo()
	{
		JSInterop.SetupVoid(CLIPBOARD_WRITE, _ => true).SetException(new JSException("Not allowed."));
		IRenderedComponent<CopyButton> copy = Render<CopyButton>(parameters => parameters.Add(component => component.ValueFactory, () => "token"));

		copy.Find("[data-testid=copy-button]").Click();

		copy.WaitForAssertion(() => Assert.Equal("Copy failed.", copy.Find("[role=status]").TextContent));
		Assert.Equal(GlyphOf(UiIcons.PROBLEM), copy.Find("[data-testid=copy-button] svg").InnerHtml);
	}

	[Theory]
	[InlineData(UiSize.Small, true)]
	[InlineData(UiSize.Medium, false)]
	public void CopyButton_HasTheSizeAsked(UiSize size, bool small)
	{
		IRenderedComponent<CopyButton> copy = Render<CopyButton>(parameters => parameters.Add(component => component.Size, size));

		Assert.Equal(small, copy.Find("[data-testid=copy-button]").ClassList.Contains("ui-icon-button--small"));
	}

	[Fact]
	public void SecretReveal_KeepsTheSecretOutOfThePageUntilAskedAndAfterwards()
	{
		int dismissed = 0;
		IRenderedComponent<SecretReveal> secret = Render<SecretReveal>(parameters => parameters
			.Add(component => component.Secret, "s3cr3t-value")
			.Add(component => component.OnDismissed, () => dismissed++));
		Assert.DoesNotContain("s3cr3t-value", secret.Markup, StringComparison.Ordinal);

		secret.Find("button[aria-label='Show secret']").Click();
		Assert.Equal("s3cr3t-value", secret.Find("code").TextContent);

		Button(secret, "I have saved it").Click();

		Assert.DoesNotContain("s3cr3t-value", secret.Markup, StringComparison.Ordinal);
		Assert.Empty(secret.FindAll("button"));
		Assert.Equal(1, dismissed);
	}

	private static IElement Button(IRenderedComponent<SecretReveal> component, string text)
		=> component.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));

	// The drawing of a glyph, as the page holds it.
	private string GlyphOf(string icon)
		=> Render<Lumeo.Icon>(parameters => parameters.Add(component => component.Svg, UiIcons.Find(icon))).Find("svg").InnerHtml;
}
