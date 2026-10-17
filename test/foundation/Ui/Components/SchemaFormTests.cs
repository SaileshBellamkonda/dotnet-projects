// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Ui.Components;

/// <summary>
/// Holds <see cref="SchemaForm"/> to the vectors of <c>schema-form-vectors.json</c>: which schemas it draws as a form,
/// and which document the entries make.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaFormTests : KitTestContext
{
	private static readonly string _vectorFile = Path.Combine(AppContext.BaseDirectory, "Components", "schema-form-vectors.json");

	/// <summary>Gets the names of the vectors.</summary>
	public static TheoryData<string> Vectors
	{
		get
		{
			TheoryData<string> names = new();

			foreach (JsonNode? vector in ReadVectors())
			{
				names.Add(vector!["name"]!.GetValue<string>());
			}

			return names;
		}
	}

	[Theory]
	[MemberData(nameof(Vectors))]
	public async Task Vector_Passes(string name)
	{
		JsonObject vector = ReadVectors().Select(node => node!.AsObject()).Single(node => node["name"]!.GetValue<string>() == name);
		string? value = vector["value"]?.ToJsonString();
		string? document = value;
		bool? valid = null;
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters
			.Add(component => component.Schema, vector["schema"]!.ToJsonString())
			.Add(component => component.Value, value)
			.Add(component => component.ValueChanged, (string? changed) => document = changed)
			.Add(component => component.ValidityChanged, (bool changed) => valid = changed));

		if (vector["supported"]?.GetValue<bool>() == false)
		{
			// The JSON editor takes the place of the form.
			Assert.Single(form.FindComponents<JsonEditor>());
			Assert.Equal(value, document);
			return;
		}

		Assert.Empty(form.FindComponents<JsonEditor>());

		foreach ((string path, JsonNode? entry) in vector["input"]?.AsObject() ?? new JsonObject())
		{
			await EnterAsync(form, path, entry!).ConfigureAwait(true);
		}

		bool expected = vector["valid"]!.GetValue<bool>();
		Assert.Equal(expected, valid);

		if (expected)
		{
			Assert.NotNull(document);
			Assert.True(JsonNode.DeepEquals(vector["expected"], JsonNode.Parse(document)), $"Expected {vector["expected"]?.ToJsonString()}, got {document}.");
		}
	}

	[Fact]
	public void RequiredError_ShowsOnlyWhenAskedFor()
	{
		const string schema = """{"type":"object","properties":{"name":{"type":"string"}},"required":["name"]}""";
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters.Add(component => component.Schema, schema));
		Assert.DoesNotContain("A value is required.", form.Markup, StringComparison.Ordinal);

		form.Render(parameters => parameters.Add(component => component.ShowAllErrors, true));

		Assert.Contains("A value is required.", form.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SwitchingToJsonAndBack_KeepsTheEntries()
	{
		const string schema = """{"type":"object","properties":{"name":{"type":"string"}}}""";
		string? document = null;
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters
			.Add(component => component.Schema, schema)
			.Add(component => component.Value, """{"name":"kept"}""")
			.Add(component => component.ValueChanged, (string? changed) => document = changed));

		await form.Find("[data-testid=schema-form-mode]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		Assert.Single(form.FindComponents<JsonEditor>());
		await form.InvokeAsync(() => form.FindComponent<CodeEditor>().Instance.OnEditorChange("""{"name":"edited"}""")).ConfigureAwait(true);
		Assert.Equal("Show form", form.Find("[data-testid=schema-form-mode]").TextContent.Trim());
		await form.Find("[data-testid=schema-form-mode]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Assert.Empty(form.FindComponents<JsonEditor>());
		Assert.Equal("edited", form.Find("input").GetAttribute("value"));
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"name":"edited"}"""), JsonNode.Parse(document!)));
	}

	[Fact]
	public void EveryControl_HasItsLabelAndItsNote()
	{
		const string schema = """
			{"type":"object","properties":{"first name":{"type":"string","description":"As on the badge"},"mode":{"enum":["A"]},"quiet":{"type":"boolean"},"force":{"type":"boolean"}},"required":["first name","force"]}
			""";
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters.Add(component => component.Schema, schema));

		IElement name = form.Find(Control("first name"));
		Assert.Equal("first name (required)", form.Find($"label[for='{name.Id}']").TextContent.Trim());
		Assert.Equal("As on the badge", form.Find($"#{name.GetAttribute("aria-describedby")}").TextContent);
		Assert.Equal("true", name.GetAttribute("aria-required"));
		Assert.Equal("false", name.GetAttribute("aria-invalid"));
		Assert.Equal("mode", form.Find($"label[for='{form.Find(Control("mode")).Id}']").TextContent.Trim());
		Assert.Equal("quiet", form.Find($"label[for='{form.Find(Control("quiet")).Id}']").TextContent.Trim());
		Assert.Equal("force (required)", form.Find($"label[for='{form.Find(Control("force")).Id}']").TextContent.Trim());

		form.Render(parameters => parameters.Add(component => component.ShowAllErrors, true));

		name = form.Find(Control("first name"));
		Assert.Equal("true", name.GetAttribute("aria-invalid"));
		Assert.Equal("A value is required.", form.Find($"#{name.GetAttribute("aria-describedby")}").TextContent);
	}

	[Fact]
	public async Task ANumberThatIsClearedAgain_IsNotSet()
	{
		const string schema = """{"type":"object","properties":{"count":{"type":"integer"}}}""";
		string? document = null;
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters
			.Add(component => component.Schema, schema)
			.Add(component => component.ValueChanged, (string? changed) => document = changed));

		await EnterAsync(form, "count", "7").ConfigureAwait(true);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"count":7}"""), JsonNode.Parse(document!)));

		await EnterAsync(form, "count", "").ConfigureAwait(true);

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("{}"), JsonNode.Parse(document!)));
	}

	[Fact]
	public async Task Typing_ReportsNothingUntilTheEntryChanges()
	{
		const string schema = """{"type":"object","properties":{"code":{"type":"string","minLength":3}}}""";
		List<string?> documents = [];
		List<bool> validity = [];
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters
			.Add(component => component.Schema, schema)
			.Add(component => component.ValueChanged, (string? changed) => documents.Add(changed))
			.Add(component => component.ValidityChanged, (bool changed) => validity.Add(changed)));
		documents.Clear();
		validity.Clear();

		await form.Find(Control("code")).InputAsync(new ChangeEventArgs { Value = "ab" }).ConfigureAwait(true);

		// What is typed stays on screen when the form is drawn again.
		form.Render(parameters => parameters.Add(component => component.Class, "again"));
		Assert.Equal("ab", form.Find(Control("code")).GetAttribute("value"));
		Assert.Empty(documents);
		Assert.Empty(validity);
		Assert.Empty(form.FindAll("[data-testid=schema-field-code-error]"));

		await form.Find(Control("code")).ChangeAsync(new ChangeEventArgs { Value = "ab" }).ConfigureAwait(true);

		Assert.Equal([false], validity);
		Assert.Single(form.FindAll("[data-testid=schema-field-code-error]"));

		await form.Find(Control("code")).InputAsync(new ChangeEventArgs { Value = "abc" }).ConfigureAwait(true);
		Assert.Empty(documents);

		await form.Find(Control("code")).ChangeAsync(new ChangeEventArgs { Value = "abc" }).ConfigureAwait(true);

		Assert.Equal([false, true], validity);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"code":"abc"}"""), JsonNode.Parse(Assert.Single(documents)!)));
	}

	[Fact]
	public void DisabledForm_DisablesEveryControl()
	{
		const string schema = """{"type":"object","properties":{"name":{"type":"string"},"mode":{"enum":["A"]},"force":{"type":"boolean"}},"required":["force"]}""";
		IRenderedComponent<SchemaForm> form = Render<SchemaForm>(parameters => parameters
			.Add(component => component.Schema, schema)
			.Add(component => component.Disabled, true));

		Assert.All(
			[Control("name"), Control("mode"), Control("force"), "[data-testid=schema-form-mode]"],
			selector => Assert.True(form.Find(selector).HasAttribute("disabled"), selector));
	}

	private static JsonArray ReadVectors() => JsonNode.Parse(File.ReadAllText(_vectorFile))!.AsArray();

	private static string Control(string path) => $"[data-testid='schema-field-{path}']";

	// A text goes into an input, a number picks the entry of a list, and yes or no goes into a checkbox.
	private static async Task EnterAsync(IRenderedComponent<SchemaForm> form, string path, JsonNode entry)
	{
		switch (entry.GetValueKind())
		{
			case JsonValueKind.String:
				// A browser reports each keystroke, and the change once the field is left.
				await form.Find(Control(path)).InputAsync(new ChangeEventArgs { Value = entry.GetValue<string>() }).ConfigureAwait(true);
				await form.Find(Control(path)).ChangeAsync(new ChangeEventArgs { Value = entry.GetValue<string>() }).ConfigureAwait(true);
				break;

			case JsonValueKind.Number:
				await form.Find(Control(path)).ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
				await form.Find($"[data-testid='schema-field-{path}-option-{entry.ToJsonString()}']").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
				break;

			default:
				// A box that already shows the answer is clicked there and back, so the answer counts as given.
				if (form.Find(Control(path)).GetAttribute("aria-checked") == (entry.GetValue<bool>() ? "true" : "false"))
				{
					await form.Find(Control(path)).ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
				}

				await form.Find(Control(path)).ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
				break;
		}
	}
}
