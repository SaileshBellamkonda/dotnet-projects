// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Pins what format version 2 must leave as it is (sections 2.3.8 and 2.8): the words of version 2 are unknown options and unknown keywords in a
/// file of version 1, the words that version 2 does not reserve stay valid names, the reserved list is unchanged, and the catalog language stays at
/// version 1. Every test holds for the engine that reads version 1 only and must hold unchanged for the engine that reads version 2.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VersionOnePinTests
{
	private const string CATALOG_BODY = "entry `p` `c` uses t\n";

	/// <summary>The ids of the vectors that pin version 1.</summary>
	public static TheoryData<string> VectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.VersionOnePins())
			{
				data.Add(vector.Id);
			}

			return data;
		}
	}

	/// <summary>The ids of the vectors that pin version 1 and show the exact message of at least one diagnostic.</summary>
	public static TheoryData<string> MessageVectorIds
	{
		get
		{
			TheoryData<string> data = new();
			foreach (ReadingVector vector in ReadingVectorCatalog.VersionOnePins())
			{
				if (vector.Messages is not null)
				{
					data.Add(vector.Id);
				}
			}

			return data;
		}
	}

	/// <summary>The words that the last row of section 2.3.8 of the TextExtract specification reserves, which version 2 keeps reserved (<c>as</c> gets a meaning and stays reserved).</summary>
	public static TheoryData<string> ReservedWords => new()
	{
		"type", "as", "include", "default", "import", "catalog", "entry", "uses",
	};

	/// <summary>The words that version 2 reads as keywords of its own files, and the names of its types: none of them is reserved.</summary>
	public static TheoryData<string> WordsThatAreNotReserved => new()
	{
		"example", "input", "expect", "int", "uint", "bool", "ipv4", "ipv6", "mac", "duration", "bytes",
	};

	/// <summary>Reading a vector that pins version 1 yields exactly the listed diagnostics, in order.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(VectorIds))]
	public void Read_VersionOnePin_ReportsExactDiagnostics(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		AssertDiagnostics(result, [.. vector.Diagnostics]);
	}

	/// <summary>The messages of the pins are the messages of version 1, byte for byte.</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(MessageVectorIds))]
	public void Read_VersionOnePin_ReportsTheMessagesOfVersionOne(string vectorId)
	{
		// Arrange
		ReadingVector vector = Find(vectorId);
		Assert.NotNull(vector.Messages);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		Assert.Equal(vector.Messages.Where(static message => message is not null), result.Diagnostics.Select(static diagnostic => diagnostic.Message));
	}

	/// <summary>The reserved list is unchanged by version 2: <c>Keywords.IsReserved</c> is shared with the converter application.</summary>
	/// <param name="word">The word.</param>
	[Theory]
	[MemberData(nameof(ReservedWords))]
	public void IsReserved_WordReservedForLaterVersions_StaysReserved(string word)
	{
		// Arrange & Act
		bool reserved = Keywords.IsReserved(word);

		// Assert
		Assert.True(reserved);
	}

	/// <summary>The keywords and type names of version 2 are not added to the reserved list, so each stays a valid field name and state name.</summary>
	/// <param name="word">The word.</param>
	[Theory]
	[MemberData(nameof(WordsThatAreNotReserved))]
	public void IsReserved_WordOfVersionTwoThatIsNotReserved_StaysFree(string word)
	{
		// Arrange & Act
		bool reserved = Keywords.IsReserved(word);

		// Assert
		Assert.False(reserved);
	}

	/// <summary>The catalog language stays at version 1: <c>catalog 1</c> is read, <c>catalog 2</c> is refused with the unchanged message.</summary>
	[Fact]
	public void Parse_CatalogHeader_AcceptsOnlyVersionOne()
	{
		// Arrange & Act
		CatalogParseResult accepted = TemplateCatalog.Parse("catalog 1\n" + CATALOG_BODY);
		CatalogParseResult refused = TemplateCatalog.Parse("catalog 2\n" + CATALOG_BODY);

		// Assert
		Assert.True(accepted.Succeeded);
		Assert.False(refused.Succeeded);
		Diagnostic diagnostic = Assert.Single(refused.Diagnostics);
		Assert.Equal("TX2011 1:9", Position(diagnostic));
		Assert.Equal("Catalog format version '2' is not supported; this engine reads version 1.", diagnostic.Message);
	}

	/// <summary>The message of a catalog without a header is unchanged.</summary>
	[Fact]
	public void Parse_CatalogWithoutHeader_ReportsTheUnchangedMessage()
	{
		// Arrange & Act
		CatalogParseResult result = TemplateCatalog.Parse(CATALOG_BODY);

		// Assert
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal("TX2010 1:1", Position(diagnostic));
		Assert.Equal("The first directive must be 'catalog 1'.", diagnostic.Message);
	}

	private static ReadingVector Find(string vectorId)
	{
		return ReadingVectorCatalog.VersionOnePins().Single(vector => vector.Id == vectorId);
	}
}
