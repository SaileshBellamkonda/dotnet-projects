// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

public sealed partial class ResxReaderTests
{
	#region Values

	/// <summary>
	/// An empty value is kept as the empty string, which is a legal translation.
	/// </summary>
	[Theory]
	[InlineData("<value/>")]
	[InlineData("<value></value>")]
	[InlineData("<value />")]
	public void Read_EmptyValue_IsKeptAsAnEmptyString(string value)
	{
		// Arrange
		string text = Document("<data name=\"Log.Empty\">" + value + "</data>");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal(string.Empty, Assert.Single(entries).Value);
	}

	/// <summary>
	/// Leading, trailing and inner white space is kept exactly.
	/// </summary>
	[Theory]
	[InlineData("   ")]
	[InlineData("  padded  ")]
	[InlineData("\ttabbed\t")]
	[InlineData("two  spaces  inside")]
	public void Read_WhiteSpace_IsPreservedVerbatim(string value)
	{
		// Arrange
		string text = Document("<data name=\"Log.A\" xml:space=\"preserve\"><value>" + value + "</value></data>");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal(value, Assert.Single(entries).Value);
	}

	/// <summary>
	/// White space is kept even without <c>xml:space="preserve"</c>.
	/// </summary>
	[Fact]
	public void Read_WhiteSpaceWithoutThePreserveAttribute_IsStillPreserved()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>  keep me  </value></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("  keep me  ", Assert.Single(entries).Value);
	}

	/// <summary>
	/// XML escapes are resolved, and the braces and format specifiers of a template are left alone.
	/// </summary>
	[Fact]
	public void Read_EscapedText_IsUnescaped()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>a &lt;b&gt; &amp; &quot;c&quot; {Name,5:N2} {{x}}</value></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("a <b> & \"c\" {Name,5:N2} {{x}}", Assert.Single(entries).Value);
	}

	/// <summary>
	/// A CDATA section is read as its text.
	/// </summary>
	[Fact]
	public void Read_CDataValue_IsReadAsText()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value><![CDATA[a <b> & {Name}]]></value></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("a <b> & {Name}", Assert.Single(entries).Value);
	}

	/// <summary>
	/// Non-ASCII text survives the round trip.
	/// </summary>
	[Fact]
	public void Read_NonAsciiText_IsPreserved()
	{
		// Arrange
		string text = Document("""<data name="Log.A"><value>Größe: {Wert} – 日本語</value></data>""");

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Größe: {Wert} – 日本語", Assert.Single(entries).Value);
	}

	/// <summary>
	/// An XML parser normalizes a line break inside text to a line feed; that is what the generator sees.
	/// </summary>
	[Fact]
	public void Read_LineBreakInAValue_IsNormalizedToALineFeed()
	{
		// Arrange
		string text = "<root><data name=\"Log.A\"><value>one\r\ntwo\rthree\nfour</value></data></root>";

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("one\ntwo\nthree\nfour", Assert.Single(entries).Value);
	}

	/// <summary>
	/// A document that starts with a byte order mark character still parses.
	/// </summary>
	[Fact]
	public void Read_DocumentWithAByteOrderMark_Parses()
	{
		// Arrange
		string text = "\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?><root><data name=\"Log.A\"><value>x</value></data></root>";

		// Act
		string? error = ResxReader.Read(PATH, text, out EquatableArray<TranslationEntry> entries);

		// Assert
		Assert.Null(error);
		Assert.Equal("Log.A", Assert.Single(entries).Key);
	}

	#endregion
}
