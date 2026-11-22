// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Runs every importer vector of Appendix E.6 that concerns a legacy template (see <see cref="TemplateImportVectorCatalog"/>) against
/// <see cref="LegacyTemplateImporter.Convert(string, ImportOptions)"/>. Each test case carries the vector id as its argument, so the
/// id is part of the test name. The exact list of diagnostics, their severities, the column 1 of the importer's own codes and the exact
/// converted text are asserted; the line terminators, a leading byte-order mark and the notice must not change the outcome (sections
/// 3.1 and 3.7 of docs/dev/textextract/converter-spec.md, and section 10).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportVectorTests
{
	/// <summary>The ids of all vectors.</summary>
	public static TheoryData<string> VectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (TemplateImportVector vector in TemplateImportVectorCatalog.All())
			{
				data.Add(vector.Id);
			}

			return data;
		}
	}

	/// <summary>The ids of the vectors whose conversion succeeds.</summary>
	public static TheoryData<string> SucceedingVectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (TemplateImportVector vector in TemplateImportVectorCatalog.All())
			{
				if (vector.Converted is not null)
				{
					data.Add(vector.Id);
				}
			}

			return data;
		}
	}

	/// <summary>Converting the vector's legacy template yields exactly the listed diagnostics, in order, and exactly the listed text.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_Vector_ReportsExactDiagnosticsAndText(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult result = ConvertLegacy(vector.Legacy, Plain(vector.Limits));

		// Assert
		AssertVector(vector, result, [.. vector.Diagnostics], string.Empty);
	}

	/// <summary>CR LF between the lines gives the same diagnostics and the same text, which still ends its lines with LF (sections 3.1 and 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorWithCrLfTerminators_GivesTheSameResult(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult result = ConvertLegacy(WithCrLf(vector.Legacy), Plain(vector.Limits));

		// Assert
		AssertVector(vector, result, [.. vector.Diagnostics], string.Empty);
		Assert.True(result.Text is null || !result.Text.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>A lone CR between the lines ends a line like LF does (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorWithLoneCrTerminators_GivesTheSameResult(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult result = ConvertLegacy(WithLoneCr(vector.Legacy), Plain(vector.Limits));

		// Assert
		AssertVector(vector, result, [.. vector.Diagnostics], string.Empty);
		Assert.True(result.Text is null || !result.Text.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>A final line without terminator is a line like any other, and the output always ends with a line feed (section 3.1 of docs/dev/textextract/converter-spec.md, A.1).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorWithoutFinalTerminator_GivesTheSameResult(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult result = ConvertLegacy(WithoutFinalLineFeed(vector.Legacy), Plain(vector.Limits));

		// Assert
		AssertVector(vector, result, [.. vector.Diagnostics], string.Empty);
		Assert.True(result.Text is null || result.Text.EndsWith('\n'));
	}

	/// <summary>A leading byte-order mark is dropped: the positions count from the character after it and the text has no mark (section 2.3.1 and section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorWithLeadingByteOrderMark_GivesTheSameResult(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult result = ConvertLegacy(WithByteOrderMark(vector.Legacy), Plain(vector.Limits));

		// Assert
		AssertVector(vector, result, [.. vector.Diagnostics], string.Empty);
		Assert.True(result.Text is null || !result.Text.Contains(BYTE_ORDER_MARK, StringComparison.Ordinal));
	}

	/// <summary>
	/// With the notice the importer's own diagnostics keep their lines, those of the verification parse refer to the produced text and move
	/// down by the five lines of the notice, and the text starts with the notice (section 3.6 of docs/dev/textextract/converter-spec.md and section 10).
	/// </summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorWithNotice_ShiftsTheVerificationDiagnosticsByTheNotice(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);
		string[] expected = [.. vector.Diagnostics.Select(ShiftForNotice)];

		// Act
		ImportResult result = ConvertLegacy(vector.Legacy, Noticed(vector.Limits));

		// Assert
		AssertVector(vector, result, expected, Notice(SOURCE_PATH, UPSTREAM_TAG));
	}

	/// <summary>The same input and options give the same diagnostics and byte-identical text (section 3.8 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Convert_VectorTwice_GivesIdenticalResults(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);

		// Act
		ImportResult first = ConvertLegacy(vector.Legacy, Plain(vector.Limits));
		ImportResult second = ConvertLegacy(vector.Legacy, Plain(vector.Limits));

		// Assert
		Assert.Equal(first.Succeeded, second.Succeeded);
		Assert.Equal(first.Text, second.Text);
		Assert.Equal(first.Diagnostics, second.Diagnostics);
		if (first.Text is not null)
		{
			Assert.Equal(Encoding.UTF8.GetBytes(first.Text), Encoding.UTF8.GetBytes(second.Text!));
		}
	}

	/// <summary>
	/// A conversion that succeeds appends the diagnostics of the engine's reader unchanged: reading the converted text again with the same
	/// limits gives exactly the verification part of the result (section 3.8 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(SucceedingVectorIds))]
	public void Convert_SucceedingVector_AppendsTheReaderDiagnosticsUnchanged(string vectorId)
	{
		// Arrange
		TemplateImportVector vector = Find(vectorId);
		ImportResult result = ConvertLegacy(vector.Legacy, Plain(vector.Limits));
		Assert.NotNull(result.Text);
		TemplateOptions readerOptions = TemplateOptions.Default with { Limits = vector.Limits ?? TemplateLimits.Default };

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(result.Text, readerOptions);

		// Assert
		Diagnostic[] verification = [.. result.Diagnostics.Where(static diagnostic => !IsImporterCode(diagnostic.Code))];
		Assert.True(parsed.Succeeded);
		Assert.Equal(verification, parsed.Diagnostics.ToArray());
	}

	/// <summary>The vectors of the list are the ones of the specification: every id is unique and the catalog is not empty.</summary>
	[Fact]
	public void Catalog_Ids_AreUniqueAndComplete()
	{
		// Arrange
		string[] ids = [.. TemplateImportVectorCatalog.All().Select(static vector => vector.Id)];

		// Act
		string[] distinct = [.. ids.Distinct(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(ids.Length, distinct.Length);
		Assert.Contains("E.TX3002", ids);
		Assert.Contains("E.TX3052", ids);
		Assert.Contains("E.IMPORT-1", ids);
		Assert.Contains("E.IMPORT-ORDER-2", ids);
		Assert.Contains("E.TX3012.b", ids);
		Assert.Contains("E.TX3016.b", ids);
		Assert.Contains("E.TX3029.c", ids);
		Assert.Contains("E.TX3050.e", ids);
		Assert.Contains("E.IMPORT-7", ids);
	}

	private static TemplateImportVector Find(string vectorId)
	{
		ArgumentNullException.ThrowIfNull(vectorId);
		return TemplateImportVectorCatalog.All().Single(vector => vector.Id == vectorId);
	}

	private static void AssertVector(TemplateImportVector vector, ImportResult result, string[] diagnostics, string prefix)
	{
		if (vector.Converted is null)
		{
			AssertFailed(result, diagnostics);
		}
		else
		{
			AssertConverted(result, prefix + vector.Converted, diagnostics);
		}
	}

	private static string ShiftForNotice(string position)
	{
		string[] parts = position.Split(' ', ':');
		string code = parts[0];
		if (IsImporterCode(code) || code is "TX0001" or "TX0002" or "TX0109" or "TX0204")
		{
			return position;
		}

		int line = int.Parse(parts[1], CultureInfo.InvariantCulture);
		return code + " " + Inv(line + NOTICE_LINES) + ":" + parts[2];
	}
}
