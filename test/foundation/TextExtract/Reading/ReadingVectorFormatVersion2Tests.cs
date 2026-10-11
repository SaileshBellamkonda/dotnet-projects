// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Runs the reading vectors of format version 2 (the header versions, the type annotation and the example block of Appendix E.1) against
/// <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/>. The class carries the trait <c>Spec=FormatVersion2</c> and its name holds
/// <c>FormatVersion2</c>, so that one filter selects or leaves out every test written for the engine that reads version 2.
/// </summary>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadingVectorFormatVersion2Tests
{
	/// <summary>The ids of all reading vectors of version 2.</summary>
	public static TheoryData<string> VectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.FormatVersion2())
			{
				data.Add(vector.Id);
			}

			return data;
		}
	}

	/// <summary>The ids of the vectors that show the exact message of at least one diagnostic.</summary>
	public static TheoryData<string> MessageVectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.FormatVersion2())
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
		if (vector.Options is not null && vector.Options.Limits.MaxTemplateChars != TemplateLimits.Default.MaxTemplateChars)
		{
			// The limit counts the text as given (section 6.2, TX0001): a CR before every LF lengthens the text.
			return;
		}

		string text = vector.Text.Replace("\n", "\r\n", StringComparison.Ordinal);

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
		if (vector.Options is not null)
		{
			return;
		}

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
		if (vector.Text.StartsWith('\uFEFF') || vector.Options is not null)
		{
			return;
		}

		string text = "\uFEFF" + vector.Text;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	private static ReadingVector Find(string vectorId)
	{
		return ReadingVectorCatalog.FormatVersion2().Single(vector => vector.Id == vectorId);
	}
}
