// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportValueTests
{
	/// <summary>Value names that are not valid field names (TX3008): bad characters, a leading digit, reserved words.</summary>
	public static TheoryData<string> InvalidValueNames => new()
	{
		"1A",
		"9",
		"A-B",
		"A.B",
		"A:B",
		"key",
		"emit",
		"type",
		"as",
		"goto",
		"field",
		"state",
		"match",
		"then",
		"discard",
		"reset",
		"stop",
		"finish",
		"abort",
		"carry",
		"backfill",
		"collect",
		"required",
		"placeholder",
		"entry",
		"uses",
		"catalog",
		"default",
		"import",
		"include",
		"textextract",
		"at-end",
		"reset-all",
		"fall-through",
	};

	/// <summary>Value names that are valid field names, including names that look like options or reserved words in another case.</summary>
	public static TheoryData<string> ValidValueNames => new()
	{
		"A",
		"a",
		"Z9",
		"_x",
		"_",
		"A_b_C",
		"Key",
		"KEY",
		"Emit",
		"Type",
		"AS",
		"Required",
		"Filldown",
		"List",
		"NAME2",
		"x1y2",
	};

	// ---------------------------------------------------------------- names

	/// <summary>A name that is not a valid field name, a leading digit, a character other than letters, digits and underscore, or a reserved word, is TX3008; the value is remembered as rejected.</summary>
	/// <param name="name">The Value name.</param>
	[Theory]
	[MemberData(nameof(InvalidValueNames))]
	public void Convert_InvalidValueName_IsTx3008(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		AssertFailed(result, "TX3008 1:1");
	}

	/// <summary>A name with a non-ASCII letter is not a field name either (TX3008).</summary>
	[Fact]
	public void Convert_NonAsciiValueName_IsTx3008()
	{
		// Arrange
		string name = "caf" + (char)0xE9;

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		AssertFailed(result, "TX3008 1:1");
	}

	/// <summary>A valid name converts to the field of that name, in the case written, and its references resolve.</summary>
	/// <param name="name">The Value name.</param>
	[Theory]
	[MemberData(nameof(ValidValueNames))]
	public void Convert_ValidValueName_IsKeptAsWritten(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		string text = ConvertText(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		Assert.Equal(Converted(@"field " + name + @" `\S+`", "", "state Start", "  match `a {{" + name + "}}`"), text);
	}

	/// <summary>A name of exactly 64 characters is valid, one of 65 is not, whatever the name limit of the verification options says (E.TX3008.b).</summary>
	[Fact]
	public void Convert_ValueNameOf64And65Characters_IsAcceptedAndRejected()
	{
		// Arrange
		string name64 = new('N', 64);
		string name65 = new('N', 65);

		// Act
		string accepted = ConvertText(Lines("Value " + name64 + @" (\S+)", "", "Start", "  ^a ${" + name64 + "}"));
		ImportResult rejected = ConvertLegacy(Lines("Value " + name65 + @" (\S+)", "", "Start", "  ^a"));

		// Assert
		Assert.Equal(Converted(@"field " + name64 + @" `\S+`", "", "state Start", "  match `a {{" + name64 + "}}`"), accepted);
		AssertFailed(rejected, "TX3008 1:1");
	}

	/// <summary>Two names equal ignoring case are TX3007 at the second Value line; the first declaration stands, so its exact spelling still resolves and the other one is undeclared.</summary>
	[Fact]
	public void Convert_ValueNamesEqualIgnoringCase_AreTx3007AndTheFirstStands()
	{
		// Arrange
		string legacy = Lines(@"Value Name (\S+)", @"Value NAME (\d+)", @"Value name (\w+)", @"Value Name (\S+)", "", "Start", "  ^a ${Name}", "  ^b ${NAME}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3007 2:1", "TX3007 3:1", "TX3007 4:1", "TX3026 8:1");
	}

	/// <summary>The name rules are checked before the duplicate check: a second, invalid name that equals an earlier one ignoring case is TX3008 (E.TX3008.c).</summary>
	[Fact]
	public void Convert_InvalidNameEqualToAnEarlierOneIgnoringCase_IsTx3008NotTx3007()
	{
		// Arrange
		string legacy = Lines(@"Value Type (\S+)", @"Value type (\S+)", "", "Start", "  ^a ${Type}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3008 2:1");
	}
}
