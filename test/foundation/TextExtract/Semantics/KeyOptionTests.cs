// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the <c>key</c> field option in a single template, where it has no effect on the records (sections 2.5.1 and 3.7).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class KeyOptionTests
{
	/// <summary>A key field is a column like any other and the records are those of the same template without <c>key</c>.</summary>
	[Fact]
	public void Extract_KeyFields_DoNotChangeTheRecordsOfASingleTemplate()
	{
		// Arrange
		TextExtractTemplate keyed = Compile(
			"""
			textextract 1

			field ID    `\d+`  key
			field NAME  `\S+`

			state Start
					match `host\s+{{ID}}\s+{{NAME}}` then emit
			""");
		TextExtractTemplate plain = Compile(
			"""
			textextract 1

			field ID    `\d+`
			field NAME  `\S+`

			state Start
					match `host\s+{{ID}}\s+{{NAME}}` then emit
			""");
		const string TEXT = "host 1 a\nhost 2 b\nhost 1 c\n";

		// Act
		ExtractResult withKey = keyed.Extract(TEXT);
		ExtractResult withoutKey = plain.Extract(TEXT);

		// Assert
		AssertSameResult(withoutKey, withKey);
		Assert.Equal(
			[
				"""{"ID": "1", "NAME": "a"}""",
				"""{"ID": "2", "NAME": "b"}""",
				"""{"ID": "1", "NAME": "c"}""",
			],
			Render(withKey));
	}

	/// <summary>Duplicated key values are not merged or dropped in a single template.</summary>
	[Fact]
	public void Extract_DuplicatedKeyValues_AreKeptInASingleTemplate()
	{
		AssertVector(
			"""
			textextract 1

			field ID  `\d+`  key

			state Start
					match `{{ID}}` then emit
			""",
			"""
			1
			1
			1
			""",
			"""
			{"ID": "1"}
			{"ID": "1"}
			{"ID": "1"}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>The key field names of a template are listed in declaration order.</summary>
	[Fact]
	public void KeyFieldNames_OfTemplate_AreListedInDeclarationOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field B  `\d+`  key
			field A  `\d+`
			field C  `\d+`  key

			state Start
					match `{{B}}{{A}}{{C}}` then emit
			""");

		// Act & Assert
		Assert.Equal(["B", "C"], template.KeyFieldNames.ToArray());
		Assert.True(template.Fields[0].IsKey);
		Assert.False(template.Fields[1].IsKey);
		Assert.True(template.Fields[2].IsKey);
	}
}
