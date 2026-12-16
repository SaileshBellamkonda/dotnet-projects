// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

public sealed partial class FormatVersion2TypedVectorTests
{
	/// <summary>D.37: a template set joins on the text of the key, not on the typed value: <c>007</c> and <c>7</c> do not join.</summary>
	[Fact]
	public void Extract_D37_TemplateSet_JoinsOnTheTextOfTheKey()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 2

			field ID   `\d+`  as int  key
			field NAME `\S+`

			state Start
					match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
			""",
			"""
			textextract 2

			field ID    `\d+`  as int  key
			field COLOR `\S+`

			state Start
					match `m\s+{{ID}}\s+{{COLOR}}\s*$` then emit
			""");

		// Act
		ExtractResult apart = set.Extract(Fence("n 007 a\nm 7 b\n"));
		ExtractResult together = set.Extract(Fence("n 007 a\nm 007 b\n"));

		// Assert
		Assert.True(apart.Succeeded);
		Assert.Equal(["""{"ID": 7, "NAME": "a", "COLOR": ""}"""], TypedRecordRendering.Render(apart));
		Assert.Equal(Stats(4, 2, 2, 2, 0), apart.Statistics);
		Assert.Empty(apart.Diagnostics);
		Assert.Equal(["""{"ID": 7, "NAME": "a", "COLOR": "b"}"""], TypedRecordRendering.Render(together));
	}

	/// <summary>D.38: a template of version 1 and a template of version 2 join in one set.</summary>
	[Fact]
	public void Extract_D38_TemplatesOfBothVersions_JoinInOneSet()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 1

			field ID   `\d+`  key
			field NAME `\S+`

			state Start
					match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
			""",
			"""
			textextract 2

			field ID    `\d+`  key
			field SPEED `\d+`  as uint

			state Start
					match `s\s+{{ID}}\s+{{SPEED}}\s*$` then emit
			""");

		// Act
		ExtractResult result = set.Extract(Fence("n 1 a\ns 1 100\n"));

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["""{"ID": "1", "NAME": "a", "SPEED": 100}"""], TypedRecordRendering.Render(result));
		Assert.Equal(Stats(4, 2, 2, 2, 0), result.Statistics);
		Assert.Empty(result.Diagnostics);
	}

	/// <summary>
	/// D.43: in a template set each template converts its own result before the join, so a record that the join drops is still reported, under the
	/// name of its template, and under <c>StrictTypes</c> it fails the set.
	/// </summary>
	[Fact]
	public void Extract_D43_TemplateSet_EachTemplateConvertsItsOwnResult()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 1

			field ID   `\d+`  key
			field NAME `\S+`

			state Start
					match `n\s+{{ID}}\s+{{NAME}}\s*$` then emit
			""",
			"""
			textextract 2

			field ID    `\d+`  key
			field SPEED `\S+`  as uint

			state Start
					match `s\s+{{ID}}\s+{{SPEED}}\s*$` then emit
			""");
		const string input = "n 1 a\ns 1 100\ns 9 fast\n";

		// Act
		ExtractResult lenient = set.Extract(input);
		ExtractResult strict = set.Extract(input, ExtractOptions.Default with { StrictTypes = true });

		// Assert
		Assert.True(lenient.Succeeded);
		Assert.Equal(["""{"ID": "1", "NAME": "a", "SPEED": 100}"""], TypedRecordRendering.Render(lenient));
		Diagnostic warning = Assert.Single(lenient.Diagnostics);
		Assert.Equal("TX1101 0:0", Position(warning));
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Equal("t2", warning.Source);
		Assert.Equal("Field 'SPEED' has 1 values that are not a valid uint; they stay texts, the first in record 2.", warning.Message);
		Assert.Equal(Stats(6, 3, 3, 3, 0), lenient.Statistics);
		Assert.False(strict.Succeeded);
		Assert.Empty(strict.Records);
		Diagnostic error = Assert.Single(strict.Diagnostics);
		Assert.Equal("TX1102 0:0", Position(error));
		Assert.Equal("t2", error.Source);
		Assert.Equal("Record 2 holds a value that is not a valid uint for field 'SPEED'.", error.Message);
		Assert.Equal(Stats(6, 3, 3, 3, 0), strict.Statistics);
	}

	private static TemplateSet CreateSet(params ReadOnlySpan<string> templates)
	{
		TextExtractTemplate[] compiled = [.. templates.ToArray().Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, ["t1", "t2"]);
		Assert.True(created.Succeeded, "The set was not created: " + string.Join("; ", created.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.NotNull(created.Set);
		return created.Set;
	}
}
