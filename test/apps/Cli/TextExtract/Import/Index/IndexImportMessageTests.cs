// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// The messages of the index importer diagnostics, which section 6.1 says are written with the templates of the table of section
/// 6.5 verbatim. Where the table leaves the wording of a construct open (TX3106) only the fixed parts are checked.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportMessageTests
{
	private static string MessageOf(string entryOrHeaderLines)
	{
		ImportResult result = ConvertIndex(entryOrHeaderLines);
		Assert.False(result.Succeeded);
		return Assert.Single(result.Diagnostics).Message;
	}

	/// <summary>TX3101: the message names the column header.</summary>
	[Fact]
	public void Convert_TX3101_Message_IsTheTemplateOfTheTable()
	{
		// Act
		string message = MessageOf("x.textfsm, .*, p, c\n");

		// Assert
		Assert.Equal("The first non-comment line must be the column header 'Template, Hostname, Platform, Command'.", message);
	}

	/// <summary>TX3102: the message names the four fields.</summary>
	[Fact]
	public void Convert_TX3102_Message_IsTheTemplateOfTheTable()
	{
		// Act
		string message = MessageOf(HEADER_LINE + "\nx.textfsm, .*, p\n");

		// Assert
		Assert.Equal("Expected four fields separated by commas: Template, Hostname, Platform, Command.", message);
	}

	/// <summary>TX3103: the message quotes the hostname column.</summary>
	[Fact]
	public void Convert_TX3103_Message_QuotesTheHostnameColumn()
	{
		// Act
		string message = MessageOf(HEADER_LINE + "\nx.textfsm, core-.*, p, c\n");

		// Assert
		Assert.Equal("The hostname column 'core-.*' is not a match-all pattern; hostname filters are not supported.", message);
	}

	/// <summary>TX3104: the message quotes the template name without the <c>.textfsm</c> suffix.</summary>
	[Fact]
	public void Convert_TX3104_Message_QuotesTheNameWithoutTheSuffix()
	{
		// Act
		string message = MessageOf(HEADER_LINE + "\nbad name.textfsm, .*, p, c\n");

		// Assert
		Assert.Equal("'bad name' is not a valid template name.", message);
	}

	/// <summary>TX3105: the message is fixed.</summary>
	[Fact]
	public void Convert_TX3105_Message_IsTheTemplateOfTheTable()
	{
		// Act
		string message = MessageOf(HEADER_LINE + "\nx.textfsm, .*, p, sh[[ow\n");

		// Assert
		Assert.Equal("The command contains an empty, nested or unbalanced '[[ ]]' group.", message);
	}

	/// <summary>TX3106: the message says which pattern uses the construct, in the words of the table.</summary>
	/// <param name="platform">The platform field.</param>
	/// <param name="command">The command field.</param>
	/// <param name="which">The word that names the pattern.</param>
	[Theory]
	[InlineData("p", "show (?P<v>x)", "command")]
	[InlineData("(?P<a>x)", "show x", "platform")]
	[InlineData("(?P<a>x)", "show (?P<v>x)", "platform")]
	public void Convert_TX3106_Message_NamesThePatternThatUsesTheConstruct(string platform, string command, string which)
	{
		// Act
		string message = MessageOf(HEADER_LINE + "\nx.textfsm, .*, " + platform + ", " + command + "\n");

		// Assert
		Assert.StartsWith("The " + which + " pattern uses ", message, StringComparison.Ordinal);
		Assert.EndsWith(", which is not translated.", message, StringComparison.Ordinal);
	}
}
