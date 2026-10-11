// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Runs every reading vector of Appendix E.1 (reading a template) and E.2 (error recovery) against
/// <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/>. Each test case carries the vector id as its argument, so the
/// id is part of the test name. The vectors of E.3 onwards (extraction, template sets, catalogs, importer) are not read here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadingVectorTests
{
	/// <summary>The ids of all reading vectors.</summary>
	public static TheoryData<string> VectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.All())
			{
				data.Add(vector.Id);
			}

			return data;
		}
	}

	/// <summary>The ids of the reading vectors that show the exact message of at least one diagnostic.</summary>
	public static TheoryData<string> MessageVectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.All())
			{
				if (vector.Messages is not null)
				{
					data.Add(vector.Id);
				}
			}

			return data;
		}
	}

	/// <summary>Reading the vector's template yields exactly the listed diagnostics, in order, with the severity of section 6.2 of the TextExtract specification.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_Vector_ReportsExactDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>The messages that the specification shows for a vector are reproduced exactly.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(MessageVectorIds))]
	public void Read_VectorWithShownMessages_ReportsTheExactMessages(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		Assert.NotNull(vector.Messages);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		Assert.Equal(vector.Messages.Count, result.Diagnostics.Count);
		for (int index = 0; index < vector.Messages.Count; index++)
		{
			string? expected = vector.Messages[index];
			if (expected is not null)
			{
				Assert.Equal(expected, result.Diagnostics[index].Message);
			}
		}
	}

	/// <summary>Line terminators do not matter: CR LF between lines gives the same diagnostics (section 2.3.1).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VectorWithCrLfTerminators_ReportsTheSameDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		string text = vector.Text.Replace("\n", "\r\n", StringComparison.Ordinal);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>Line terminators do not matter: a lone CR between lines gives the same diagnostics (section 2.3.1).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VectorWithLoneCrTerminators_ReportsTheSameDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		string text = vector.Text.Replace("\n", "\r", StringComparison.Ordinal);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>A final line without terminator is a line like any other (section 2.3.1).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VectorWithoutFinalTerminator_ReportsTheSameDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		string text = vector.Text.EndsWith('\n') ? vector.Text[..^1] : vector.Text;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>A leading byte-order mark is ignored: positions count from the character after it (sections 2.3.1 and 6.1).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VectorWithLeadingByteOrderMark_ReportsTheSameDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		if (vector.Text.StartsWith('﻿'))
		{
			return;
		}

		string text = "﻿" + vector.Text;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>Reading the same text twice yields equal diagnostics: no hidden state, no culture, no clock (section 4.6).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VectorTwice_ReportsEqualDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);

		// Act
		TemplateParseResult first = TextExtractTemplate.Parse(vector.Text, vector.Options);
		TemplateParseResult second = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		Assert.Equal(first.Diagnostics.ToArray(), second.Diagnostics.ToArray());
		Assert.Equal(first.Succeeded, second.Succeeded);
	}

	private static ReadingVector Find(string vectorId)
	{
		return ReadingVectorCatalog.All().Single(vector => vector.Id == vectorId);
	}
}
