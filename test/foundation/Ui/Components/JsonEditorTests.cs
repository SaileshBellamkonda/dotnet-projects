// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="JsonEditor"/>: what it accepts, what it says about the rest, how it indents and what it shows
/// without the script of the editor. bUnit runs no script, so a test types by calling what the script calls.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonEditorTests : KitTestContext
{
	[Fact]
	public async Task TextThatIsNotJson_IsReportedWithItsPosition()
	{
		bool? valid = null;
		string? text = null;
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.ValueChanged, (string? changed) => text = changed)
			.Add(component => component.ValidityChanged, (bool changed) => valid = changed));
		Assert.True(valid);

		await TypeAsync(editor, "{ oops").ConfigureAwait(true);

		Assert.False(valid);
		Assert.Equal("{ oops", text);
		IElement error = editor.Find("[data-testid=json-error]");
		Assert.StartsWith("Not valid JSON (line 1, position ", error.TextContent, StringComparison.Ordinal);
		Assert.Equal("alert", error.GetAttribute("role"));
		Assert.Equal(error.Id, Group(editor).GetAttribute("aria-describedby"));
		Assert.True(FormatButton(editor).HasAttribute("disabled"));
	}

	[Fact]
	public async Task TheValidity_IsReportedOnlyWhenItChanges()
	{
		List<bool> reported = [];
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.ValidityChanged, (bool changed) => reported.Add(changed)));

		await TypeAsync(editor, "{").ConfigureAwait(true);
		await TypeAsync(editor, "{\"a\"").ConfigureAwait(true);
		await TypeAsync(editor, """{"a":1}""").ConfigureAwait(true);
		await TypeAsync(editor, """{"a":2}""").ConfigureAwait(true);

		Assert.Equal([true, false, true], reported);
		Assert.Empty(editor.FindAll("[data-testid=json-error]"));
		Assert.False(Group(editor).HasAttribute("aria-describedby"));
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public void ABlankText_IsRefusedOnlyWhenAValueIsRequired(bool required, bool acceptable)
	{
		bool? valid = null;

		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.Required, required)
			.Add(component => component.ValidityChanged, (bool changed) => valid = changed));

		Assert.Equal(acceptable, valid);
		Assert.Equal(required, editor.FindAll("[data-testid=json-error]").Count == 1);
		Assert.True(FormatButton(editor).HasAttribute("disabled"));
	}

	[Fact]
	public void Format_IndentsTheDocumentAndGivesItToTheEditor()
	{
		string? text = null;
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.Value, """{"a":1}""")
			.Add(component => component.ValueChanged, (string? changed) => text = changed));

		FormatButton(editor).Click();

		Assert.NotNull(text);
		Assert.Contains('\n', text);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(text), JsonNode.Parse("""{"a":1}""")));
		Assert.Equal(text, editor.FindComponent<CodeEditor>().Instance.Value);
	}

	[Fact]
	public async Task WhatTheUserTyped_SurvivesAParentThatDoesNotBind()
	{
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters.Add(component => component.Value, "1"));
		await TypeAsync(editor, "2").ConfigureAwait(true);

		editor.Render(parameters => parameters.Add(component => component.Value, "1"));
		Assert.Equal("2", editor.FindComponent<CodeEditor>().Instance.Value);

		editor.Render(parameters => parameters.Add(component => component.Value, "3"));
		Assert.Equal("3", editor.FindComponent<CodeEditor>().Instance.Value);
	}

	[Fact]
	public void ReadOnly_OffersNoChange()
	{
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters.Add(component => component.ReadOnly, true));

		Assert.True(editor.FindComponent<CodeEditor>().Instance.ReadOnly);
		Assert.Empty(editor.FindAll("[data-testid=json-format]"));
		Assert.False(Group(editor).HasAttribute("aria-disabled"));
	}

	[Fact]
	public void Disabled_IsReadOnlyAndSaysSo()
	{
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.Value, "1")
			.Add(component => component.Disabled, true));

		Assert.True(editor.FindComponent<CodeEditor>().Instance.ReadOnly);
		Assert.Equal("true", Group(editor).GetAttribute("aria-disabled"));
		Assert.True(FormatButton(editor).HasAttribute("disabled"));
		Assert.True(editor.Find("[data-testid=json-fallback]").HasAttribute("disabled"));
		Assert.Contains("ui-json-editor--disabled", editor.Find("[data-testid=json-editor]").ClassList);
	}

	[Fact]
	public void TheLabel_NamesTheEditorAndTheTextShownUntilItRuns()
	{
		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters
			.Add(component => component.Label, "Input")
			.Add(component => component.Value, """{"a":1}""")
			.Add(component => component.Lines, 3));

		IElement fallback = editor.Find("[data-testid=json-fallback]");
		string? label = fallback.GetAttribute("aria-labelledby");
		Assert.Equal("Input", editor.Find($"#{label}").TextContent);
		Assert.Equal(label, Group(editor).GetAttribute("aria-labelledby"));
		Assert.Equal("""{"a":1}""", fallback.GetAttribute("value"));
		Assert.True(fallback.HasAttribute("readonly"));
		Assert.Equal("3", fallback.GetAttribute("rows"));
		Assert.Equal("4.5em", editor.FindComponent<CodeEditor>().Instance.Height);
	}

	[Fact]
	public async Task TheTextBoxOfTheEditor_IsNamedOnceByTheScriptOfTheKit()
	{
		BunitJSModuleInterop kit = JSInterop.SetupModule(SCRIPT_PATH);
		kit.SetupVoid("nameEditorTextBox", _ => true).SetVoidResult();

		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>();
		Assert.Single(kit.Invocations["nameEditorTextBox"]).Arguments[0].ShouldBeElementReferenceTo(editor.Find(".ui-json-surface"));
		await TypeAsync(editor, "{").ConfigureAwait(true);

		Assert.Single(kit.Invocations["nameEditorTextBox"]);
	}

	[Theory]
	[InlineData(null, "http://localhost/app/_content/GoldBull.Ui/vendor/codemirror")]
	[InlineData("https://cdn.example.com/esm", "https://cdn.example.com/esm")]
	public void TheModules_ComeFromThePackageUnlessAnotherAddressIsGiven(string? esmBase, string imported)
	{
		Services.AddSingleton<NavigationManager>(new SubPathNavigationManager());

		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters.Add(component => component.EsmBase, esmBase));

		Assert.Equal(imported, editor.FindComponent<CodeEditor>().Instance.EsmBase);
	}

	[Fact]
	public void AnEditorThatCannotBeLoaded_LeavesTheTextReadable()
	{
		BunitJSModuleInterop module = JSInterop.SetupModule(invocation => invocation.Arguments is [string path] && path.Contains("code-editor.js", StringComparison.Ordinal));
		module.Mode = JSRuntimeMode.Loose;
		module.SetupVoid("init", _ => true).SetException(new JSException("The module could not be imported."));

		IRenderedComponent<JsonEditor> editor = Render<JsonEditor>(parameters => parameters.Add(component => component.Value, "1"));

		editor.WaitForAssertion(() => Assert.Contains("could not be loaded", editor.Find("[data-testid=json-load-error]").TextContent, StringComparison.Ordinal));
		Assert.Equal("1", editor.Find("[data-testid=json-fallback]").GetAttribute("value"));
	}

	private static Task TypeAsync(IRenderedComponent<JsonEditor> editor, string text)
		=> editor.InvokeAsync(() => editor.FindComponent<CodeEditor>().Instance.OnEditorChange(text));

	// The wrapper that Lumeo draws around the editor.
	private static IElement Group(IRenderedComponent<JsonEditor> editor) => editor.Find(".ui-json-code");

	private static IElement FormatButton(IRenderedComponent<JsonEditor> editor) => editor.Find("[data-testid=json-format]");

	private sealed class SubPathNavigationManager : NavigationManager
	{
		public SubPathNavigationManager() => Initialize("http://localhost/app/", "http://localhost/app/");
	}
}
