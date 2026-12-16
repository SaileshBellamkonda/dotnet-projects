// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Unit tests for <see cref="ResxReader"/>: which entries of a <c>.resx</c> document count, how their text is read, and that a
/// bad document is reported instead of thrown.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ResxReaderTests
{
	private const string PATH = "/project/Messages/LogMessages.de.resx";

	// One level of the space indentation of the XML below, written as a hole so that the source lines start with tabs only.
	private const string INDENT = "  ";

	private const string PROLOG = $"""
		<?xml version="1.0" encoding="utf-8"?>
		<root>
		{INDENT}<xsd:schema id="root" xmlns="" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
		{INDENT}{INDENT}<xsd:element name="root" msdata:IsDataSet="true" />
		{INDENT}</xsd:schema>
		{INDENT}<resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
		{INDENT}<resheader name="version"><value>2.0</value></resheader>
		{INDENT}<!-- a comment -->
		""";

	#region Entries

	/// <summary>
	/// Plain entries are returned in the order they are written, with the text of their value.
	/// </summary>
	[Fact]
	public void Read_PlainEntries_ReturnsThemInOrder()
	{
		// Arrange
		string text = Document("""
			<data name="Zeta.Last" xml:space="preserve"><value>Z</value></data>
			<data name="Alpha.First" xml:space="preserve"><value>A</value></data>
			<data name="Mid.Middle"><value>M</value></data>
			""");
		List<string> expectedKeys = ["Zeta.Last", "Alpha.First", "Mid.Middle"];
		List<string> expectedValues = ["Z", "A", "M"];

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		List<string> keys = [.. entries.Select(entry => entry.Key)];
		List<string> values = [.. entries.Select(entry => entry.Value)];
		Assert.Equal(expectedKeys, keys);
		Assert.Equal(expectedValues, values);
	}

	/// <summary>
	/// An empty resx file is valid and has no entries.
	/// </summary>
	[Fact]
	public void Read_NoEntries_ReturnsAnEmptyList()
	{
		// Arrange & Act
		string? error = ResxReader.Read(PATH, "<root></root>", out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Empty(entries);
	}

	/// <summary>
	/// Headers, comments and the schema are not entries.
	/// </summary>
	[Fact]
	public void Read_HeadersCommentsAndSchema_AreIgnored()
	{
		// Arrange
		string text = PROLOG + "\n  <data name=\"Log.Real\"><value>real</value></data>\n  <!-- trailing -->\n</root>\n";

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		TranslationEntry entry = Assert.Single(entries);
		Assert.Equal("Log.Real", entry.Key);
		Assert.Equal("real", entry.Value);
	}

	/// <summary>
	/// A <c>&lt;comment&gt;</c> child of an entry is not its value.
	/// </summary>
	[Fact]
	public void Read_EntryWithAComment_UsesTheValue()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>the value</value><comment>the comment</comment></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("the value", Assert.Single(entries).Value);
	}

	/// <summary>
	/// An entry that carries a <c>type</c> attribute (a file reference or a serialized object) is skipped.
	/// </summary>
	[Fact]
	public void Read_EntryWithATypeAttribute_IsSkipped()
	{
		// Arrange
		string text = Document("""
			<data name="Log.File" type="System.Resources.ResXFileRef, System.Windows.Forms"><value>a.txt;System.String</value></data>
			<data name="Log.Keep"><value>keep</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.Keep", Assert.Single(entries).Key);
	}

	/// <summary>
	/// An entry that carries a <c>mimetype</c> attribute (a binary blob) is skipped.
	/// </summary>
	[Fact]
	public void Read_EntryWithAMimetypeAttribute_IsSkipped()
	{
		// Arrange
		string text = Document("""
			<data name="Log.Blob" mimetype="application/x-microsoft.net.object.binary.base64"><value>AAEAAAD</value></data>
			<data name="Log.Keep"><value>keep</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.Keep", Assert.Single(entries).Key);
	}

	/// <summary>
	/// An entry with no <c>&lt;value&gt;</c> element is skipped.
	/// </summary>
	[Fact]
	public void Read_EntryWithoutAValue_IsSkipped()
	{
		// Arrange
		string text = Document("""
			<data name="Log.NoValue"><comment>nothing here</comment></data>
			<data name="Log.Bare" />
			<data name="Log.Keep"><value>keep</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.Keep", Assert.Single(entries).Key);
	}

	/// <summary>
	/// An entry without a name, or with an empty one, is skipped.
	/// </summary>
	[Fact]
	public void Read_EntryWithoutAName_IsSkipped()
	{
		// Arrange
		string text = Document("""
			<data><value>nameless</value></data>
			<data name=""><value>empty name</value></data>
			<data name="Log.Keep"><value>keep</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.Keep", Assert.Single(entries).Key);
	}

	/// <summary>
	/// Only entries directly below the root count.
	/// </summary>
	[Fact]
	public void Read_EntryBelowAnotherElement_IsSkipped()
	{
		// Arrange
		string text = Document("""
			<group><data name="Log.Nested"><value>nested</value></data></group>
			<data name="Log.Keep"><value>keep</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.Keep", Assert.Single(entries).Key);
	}

	/// <summary>
	/// When an entry has several values the first one counts.
	/// </summary>
	[Fact]
	public void Read_EntryWithTwoValues_UsesTheFirst()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>first</value><value>second</value></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("first", Assert.Single(entries).Value);
	}

	/// <summary>
	/// A key defined twice is returned twice, so the planner can report the duplicate.
	/// </summary>
	[Fact]
	public void Read_DuplicateKeys_AreBothReturned()
	{
		// Arrange
		string text = Document("""
			<data name="Log.A"><value>one</value></data>
			<data name="Log.A"><value>two</value></data>
			""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal(2, entries.Length);
	}

	#endregion

	#region Invalid documents

	/// <summary>
	/// A document that is not well-formed returns an error and no entries; it never throws.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("not xml at all")]
	[InlineData("<root><data name=\"a\"><value>x</value></data>")]
	[InlineData("<root><data name=\"a\"><value>x</data></value></root>")]
	[InlineData("<root><data name=a><value>x</value></data></root>")]
	[InlineData("<root><data name=\"a\"><value>&undefined;</value></data></root>")]
	[InlineData("<root><<</root>")]
	public void Read_MalformedXml_ReturnsAnErrorAndNoEntries(string text)
	{
		// Arrange & Act
		string? error = null;
		EquatableArray<TranslationEntry> entries = default;
		Exception? thrown = Record.Exception(() => error = ResxReader.Read(PATH, text, out entries));

		// Assert
		Assert.Null(thrown);
		Assert.False(string.IsNullOrWhiteSpace(error));
		Assert.Empty(entries);
	}

	/// <summary>
	/// A well-formed document whose root is not <c>&lt;root&gt;</c> is not a resx file.
	/// </summary>
	[Theory]
	[InlineData("<resources><data name=\"a\"><value>x</value></data></resources>")]
	[InlineData("<Root/>")]
	public void Read_WrongRoot_ReturnsAnError(string text)
	{
		// Arrange & Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.NotNull(error);
		Assert.Contains("<root>", error, StringComparison.Ordinal);
		Assert.Empty(entries);
	}

	/// <summary>
	/// A document type declaration is refused, so an external entity can neither read a file nor reach the network.
	/// </summary>
	[Fact]
	public void Read_DocumentTypeDeclaration_ReturnsAnErrorAndReadsNothing()
	{
		// Arrange
		const string TEXT = """
			<?xml version="1.0"?>
			<!DOCTYPE root [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
			<root><data name="Log.A"><value>&secret;</value></data></root>
			""";

		// Act
		string? error = ResxReader.Read(PATH, TEXT, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.NotNull(error);
		Assert.Contains("DTD", error, StringComparison.Ordinal);
		Assert.Empty(entries);
	}

	/// <summary>
	/// An internal entity cannot be used to expand text either (a "billion laughs" document is refused outright).
	/// </summary>
	[Fact]
	public void Read_InternalEntityExpansion_IsRefused()
	{
		// Arrange
		const string TEXT = """
			<!DOCTYPE root [<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;">]>
			<root><data name="Log.A"><value>&b;</value></data></root>
			""";

		// Act
		string? error = ResxReader.Read(PATH, TEXT, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.NotNull(error);
		Assert.Empty(entries);
	}

	#endregion

	#region Locations

	/// <summary>
	/// Every entry's location carries the file path.
	/// </summary>
	[Fact]
	public void Read_Entries_CarryTheFilePath()
	{
		// Arrange
		string text = Document("""
			<data name="Log.A"><value>a</value></data>
			<data name="Log.B"><value>b</value></data>
			""");

		// Act
		_ = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.All(entries, entry => Assert.Equal(PATH, entry.Location?.FilePath));
	}

	/// <summary>
	/// The location of an entry is the zero-based line its <c>&lt;data&gt;</c> element starts on.
	/// </summary>
	[Fact]
	public void Read_Entries_CarryAZeroBasedLine()
	{
		// Arrange
		string text = string.Join(
			'\n',
			"<?xml version=\"1.0\" encoding=\"utf-8\"?>",
			"<root>",
			"  <!-- comment -->",
			"  <data name=\"Log.A\"><value>a</value></data>",
			"",
			"  <data name=\"Log.B\">",
			"    <value>b</value>",
			"  </data>",
			"</root>");

		// Act
		_ = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Equal(3, entries[0].Location!.LineSpan.Start.Line);
		Assert.Equal(5, entries[1].Location!.LineSpan.Start.Line);
		Assert.All(entries, entry => Assert.True(entry.Location!.LineSpan.Start.Character >= 0));
	}

	/// <summary>
	/// Entries that start on the first line are on line zero.
	/// </summary>
	[Fact]
	public void Read_EntryOnTheFirstLine_IsOnLineZero()
	{
		// Arrange & Act
		_ = ResxReader.Read(PATH, "<root><data name=\"Log.A\"><value>a</value></data></root>", out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Equal(0, Assert.Single(entries).Location!.LineSpan.Start.Line);
	}

	#endregion

	#region Equality

	/// <summary>
	/// Reading the same text twice yields equal entries, which is what lets the incremental pipeline treat the file as unchanged.
	/// </summary>
	[Fact]
	public void Read_SameText_ReturnsEqualEntries()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>a {B}</value></data>""");

		// Act
		_ = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> first);
		_ = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> second);

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>
	/// Changing a value changes the entries.
	/// </summary>
	[Fact]
	public void Read_ChangedValue_ReturnsDifferentEntries()
	{
		// Arrange & Act
		_ = ResxReader.Read(PATH, Document("""<data name="Log.A"><value>one</value></data>"""), out EquatableArray<TranslationEntry> first);
		_ = ResxReader.Read(PATH, Document("""<data name="Log.A"><value>two</value></data>"""), out EquatableArray<TranslationEntry> second);

		// Assert
		Assert.NotEqual(first, second);
	}

	#endregion

	private static string Document(string body) => "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n" + body + "\n</root>\n";
}
