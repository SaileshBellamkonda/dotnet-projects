// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the <c>schema</c> command: a JSON Schema of one record of the template, or of the templates that a catalog selects.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaCommandTests
{
	private const string EVERY_TYPE =
		"textextract 3\n"
		+ "field T `\\S+` required\n"
		+ "field L `\\S+` collect\n"
		+ "field I `\\S+` as int required\n"
		+ "field U `\\S+` as uint\n"
		+ "field B `\\S+` as bool\n"
		+ "field A `\\S+` as ipv4\n"
		+ "field V `\\S+` as ipv6\n"
		+ "field M `\\S+` as mac\n"
		+ "field D `\\S+` as duration\n"
		+ "field Y `\\S+` as bytes\n"
		+ "field N `\\S+` as decimal\n"
		+ "field P `\\S+` as cidr4\n"
		+ "field Q `\\S+` as cidr6\n"
		+ "state Start\n"
		+ "  match `{{T}} {{L}} {{I}} {{U}} {{B}} {{A}} {{V}} {{M}} {{D}} {{Y}} {{N}} {{P}} {{Q}}$` then emit\n";

	/// <summary>Gets the labels of the command lines of <c>schema</c> that are usage errors.</summary>
	public static TheoryData<string, string> UsageErrors =>
	new()
	{
		{ "nothing", "missing argument; usage: schema (<template>" },
		{ "surplus", "surplus argument" },
		{ "stats", "unknown option '--stats'" },
		{ "format", "unknown option '--format'" },
		{ "catalog-without-command", "option '--catalog' needs '--platform' and '--command'" },
		{ "platform-without-catalog", "need '--catalog'" },
		{ "missing-template-file", "none.textextract' does not exist" },
	};

	/// <summary>
	/// Each column has the type of its cell in the JSON that <c>run</c> prints; the text and list columns are required, the typed ones
	/// are not, and no other key is allowed.
	/// </summary>
	[Fact]
	public void Run_EveryType_PrintsTheSchemaOfARecord()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", EVERY_TYPE);

		// Act
		ProbeResult result = workspace.RunWith(["schema", Path.Combine(workspace.Source, "t.textextract")]);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		Assert.StartsWith("{\n  \"$schema\": \"https://json-schema.org/draft/2020-12/schema\",\n  \"type\": \"object\",\n", result.StandardOutput, StringComparison.Ordinal);
		Assert.EndsWith("}\n", result.StandardOutput, StringComparison.Ordinal);
		AssertEqualJson(
			"""
			{
			"$schema": "https://json-schema.org/draft/2020-12/schema",
			"type": "object",
			"properties": {
			"T": {"type": "string"},
			"L": {"type": "array", "items": {"type": "string"}},
			"I": {"type": "integer"},
			"U": {"type": "integer", "minimum": 0},
			"B": {"type": "boolean"},
			"A": {"type": "string"},
			"V": {"type": "string"},
			"M": {"type": "string"},
			"D": {"type": "string"},
			"Y": {"type": "integer", "minimum": 0},
			"N": {"type": "number"},
			"P": {"type": "string"},
			"Q": {"type": "string"}
			},
			"required": ["T", "L"],
			"additionalProperties": false
			}
			""",
			result.StandardOutput);
	}

	/// <summary>The schema of the templates of a catalog entry has the joined columns of their set.</summary>
	[Fact]
	public void Run_Catalog_PrintsTheSchemaOfTheJoinedColumns()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", "catalog 1\nentry `lab` `show x` uses names, sizes\n");
		workspace.AddSource("names.textextract", "textextract 1\nfield ID `\\d+` key\nfield NAME `\\w+`\nstate Start\n  match `{{ID}} {{NAME}}$` then emit\n");
		workspace.AddSource("sizes.textextract", "textextract 2\nfield ID `\\d+` key\nfield MTU `\\d+` as int\nstate Start\n  match `{{ID}} mtu {{MTU}}$` then emit\n");

		// Act
		ProbeResult result = workspace.RunWith(["schema", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x"]);

		// Assert
		result.AssertExitCode(0);
		JsonElement schema = JsonDocument.Parse(result.StandardOutput).RootElement;
		Assert.Equal(["ID", "NAME", "MTU"], schema.GetProperty("properties").EnumerateObject().Select(static property => property.Name));
		AssertEqualJson("""["ID", "NAME"]""", schema.GetProperty("required").GetRawText());
	}

	/// <summary>A diagnostic of a template that a catalog selects is named by that template.</summary>
	[Fact]
	public void Run_CatalogWithAWarning_NamesTheTemplate()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", "catalog 1\nentry `lab` `show x` uses only\n");
		workspace.AddSource("only.textextract", "textextract 1\nfield A `\\S+`\nfield UNUSED `\\S+`\nstate Start\n  match `{{A}}$` then emit\n");

		// Act
		ProbeResult result = workspace.RunWith(["schema", "--catalog", workspace.Source, "--platform", "lab", "--command", "show x"]);

		// Assert
		result.AssertExitCode(0);
		Assert.StartsWith("only:3:7: Warning TX0112: ", Assert.Single(result.ErrorLines), StringComparison.Ordinal);
	}

	/// <summary>The warnings of reading go to standard error, so that standard output stays the schema.</summary>
	[Fact]
	public void Run_TemplateWithAWarning_PrintsTheSchemaAndTheWarningApart()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `\\S+`\nfield UNUSED `\\S+`\nstate Start\n  match `{{A}}$` then emit\n");
		string template = Path.Combine(workspace.Source, "t.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["schema", template]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(2, JsonDocument.Parse(result.StandardOutput).RootElement.GetProperty("properties").EnumerateObject().Count());
		Assert.Equal([template + ":3:7: Warning TX0112: Field 'UNUSED' is never referenced by a rule; its value is always empty."], result.ErrorLines);
	}

	/// <summary>A template that does not read has no schema.</summary>
	[Fact]
	public void Run_TemplateWithAReadingError_ExitsOne()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `(`\nstate Start\n  match `{{A}}` then emit\n");

		// Act
		ProbeResult result = workspace.RunWith(["schema", Path.Combine(workspace.Source, "t.textextract")]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains("TX0309", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>Every command-line and file error of <c>schema</c> is one line on standard error and exit code 2.</summary>
	/// <param name="label">Which command line to use.</param>
	/// <param name="reason">A part of the line that says why.</param>
	[Theory]
	[MemberData(nameof(UsageErrors))]
	public void Run_UsageError_ExitsTwoWithOneLine(string label, string reason)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}$` then emit\n");
		string template = Path.Combine(workspace.Source, "t.textextract");
		string[] arguments = label switch
		{
			"nothing" => ["schema"],
			"surplus" => ["schema", template, template],
			"stats" => ["schema", template, "--stats"],
			"format" => ["schema", template, "--format", "json"],
			"catalog-without-command" => ["schema", "--catalog", workspace.Source, "--platform", "lab"],
			"platform-without-catalog" => ["schema", template, "--platform", "lab"],
			"missing-template-file" => ["schema", Path.Combine(workspace.Source, "none.textextract")],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};

		// Act
		ProbeResult result = workspace.RunWith(arguments);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Contains(reason, result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A cancelled run ends with 130 and writes no schema.</summary>
	[Fact]
	public void Run_Cancelled_Exits130()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("t.textextract", EVERY_TYPE);
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();
		using MemoryStream output = new();
		using MemoryStream error = new();

		// Act
		int exitCode = ConverterApplication.Run(["schema", Path.Combine(workspace.Source, "t.textextract")], output, error, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(output.ToArray());
		Assert.Equal("error: cancelled\n", Encoding.UTF8.GetString(error.ToArray()));
	}

	private static void AssertEqualJson(string expected, string actual) =>
		Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(expected).RootElement, JsonDocument.Parse(actual).RootElement), "The JSON differs: " + actual);
}
