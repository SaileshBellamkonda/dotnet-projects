// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="EmbeddedTemplateSource"/>: the names of the resources below a prefix, and the streams it opens.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmbeddedTemplateSourceTests
{
	private const string FIXED_MESSAGE = "The template source holds no resource of that name.";

	/// <summary>
	/// Verifies that the names are the resources below the prefix, without the prefix, in ordinal order: a resource that only starts like the prefix, one in another case, one outside it and the prefix alone are not names.
	/// </summary>
	[Fact]
	public void Names_ListsTheResourcesBelowThePrefixWithoutItInOrdinalOrder()
	{
		// Arrange
		ResourceAssembly assembly = new(
			("acme/z.template", "z"),
			("acme/a.template", "a"),
			("other/x.template", "x"),
			("acme/sub/b.template", "b"),
			("acme2/y.template", "y"),
			("Acme/up.template", "up"),
			("acme/", "prefix alone"),
			("acme/B.template", "B"));

		// Act
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Assert
		Assert.Equal(["B.template", "a.template", "sub/b.template", "z.template"], source.Names);
		Assert.IsNotAssignableFrom<string[]>(source.Names);
	}

	/// <summary>
	/// Verifies that a prefix without a trailing separator is matched as it is given: a name is whatever follows the exact prefix, the separator included, and a resource that only starts like the prefix is listed with the rest of its name. Each name opens
	/// the resource it came from.
	/// </summary>
	[Fact]
	public void Names_WithAPrefixWithoutASeparator_AreTheRemainderAfterTheExactPrefix()
	{
		// Arrange
		ResourceAssembly assembly = new(("acme2/y.template", "yankee"), ("acme/a.template", "alpha"), ("other/x.template", "x"));
		EmbeddedTemplateSource source = new(assembly, "acme");

		// Act
		using StreamReader first = new(source.Open("/a.template"));
		using StreamReader second = new(source.Open("2/y.template"));
		string firstText = first.ReadToEnd();
		string secondText = second.ReadToEnd();

		// Assert
		Assert.Equal(["/a.template", "2/y.template"], source.Names);
		Assert.Equal("alpha", firstText);
		Assert.Equal("yankee", secondText);
		Assert.Equal(["acme/a.template", "acme2/y.template"], assembly.Requested);
	}

	/// <summary>
	/// Verifies that an assembly with nothing below the prefix gives an empty source.
	/// </summary>
	[Fact]
	public void Names_WithNothingBelowThePrefix_IsEmpty()
	{
		// Arrange
		ResourceAssembly assembly = new(("other/x.template", "x"), ("acme", "no separator"));

		// Act
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Assert
		Assert.Empty(source.Names);
	}

	/// <summary>
	/// Verifies that the names are read once, when the source is made: a resource added to the assembly later is not listed and cannot be opened.
	/// </summary>
	[Fact]
	public void Names_AreFixedWhenTheSourceIsMade()
	{
		// Arrange
		ResourceAssembly assembly = new(("acme/first.template", "first"));
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Act
		assembly.Add("acme/later.template", "later");
		FileNotFoundException failure = Assert.Throws<FileNotFoundException>(() => source.Open("later.template"));

		// Assert
		Assert.Equal(["first.template"], source.Names);
		Assert.Equal(FIXED_MESSAGE, failure.Message);
		Assert.Empty(assembly.Requested);
	}

	/// <summary>
	/// Verifies that a listed name opens the content of the resource with the prefix put back, and that every call gives a new stream that starts at its beginning.
	/// </summary>
	[Fact]
	public void Open_WithAListedName_GivesANewStreamOfTheContentEachTime()
	{
		// Arrange
		ResourceAssembly assembly = new(("acme/sub/b.template", "bravo"), ("acme/a.template", "alpha"));
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Act
		Stream first = source.Open("sub/b.template");
		Stream second = source.Open("sub/b.template");
		using StreamReader firstReader = new(first);
		string firstText = firstReader.ReadToEnd();
		long secondStart = second.Position;
		using StreamReader secondReader = new(second);
		string secondText = secondReader.ReadToEnd();
		using StreamReader otherReader = new(source.Open("a.template"));
		string otherText = otherReader.ReadToEnd();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("bravo", firstText);
		Assert.Equal(0, secondStart);
		Assert.Equal("bravo", secondText);
		Assert.Equal("alpha", otherText);
		Assert.Equal(["acme/sub/b.template", "acme/sub/b.template", "acme/a.template"], assembly.Requested);
	}

	/// <summary>
	/// Verifies that a name that the source does not list is refused with fixed text, whether the assembly holds a resource of that name or not, and that the assembly is not asked for it.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("missing.template")]
	[InlineData("")]
	[InlineData("A.template")]
	[InlineData("../other/x.template")]
	[InlineData("acme/a.template")]
	[InlineData("x.template")]
	public void Open_WithAnUnlistedName_IsRefusedWithFixedText(string name)
	{
		// Arrange
		ResourceAssembly assembly = new(("acme/a.template", "alpha"), ("other/x.template", "x"), ("x.template", "outside"), ("acme/", "prefix alone"));
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Act
		FileNotFoundException failure = Assert.Throws<FileNotFoundException>(() => source.Open(name));

		// Assert
		Assert.Equal(FIXED_MESSAGE, failure.Message);
		Assert.Empty(assembly.Requested);
	}

	/// <summary>
	/// Verifies that a name that the assembly lists but cannot open is refused like an unlisted one.
	/// </summary>
	[Fact]
	public void Open_WhenTheAssemblyGivesNoStream_IsRefusedWithFixedText()
	{
		// Arrange
		ResourceAssembly assembly = new(("acme/gone.template", null));
		EmbeddedTemplateSource source = new(assembly, "acme/");

		// Act
		FileNotFoundException failure = Assert.Throws<FileNotFoundException>(() => source.Open("gone.template"));

		// Assert
		Assert.Equal(["gone.template"], source.Names);
		Assert.Equal(FIXED_MESSAGE, failure.Message);
		Assert.Equal(["acme/gone.template"], assembly.Requested);
	}

	/// <summary>
	/// Verifies that a missing name is an argument error and not a missing resource.
	/// </summary>
	[Fact]
	public void Open_WithNull_ThrowsArgumentNullException()
	{
		// Arrange
		EmbeddedTemplateSource source = new(new ResourceAssembly(("acme/a.template", "alpha")), "acme/");

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => source.Open(null!));

		// Assert
		Assert.Equal("name", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the constructor refuses a missing assembly.
	/// </summary>
	[Fact]
	public void Constructor_WithNoAssembly_ThrowsArgumentNullException()
	{
		// Arrange & Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new EmbeddedTemplateSource(null!, "acme/"));

		// Assert
		Assert.Equal("assembly", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the constructor refuses a missing, empty or blank prefix, because an empty prefix would list every resource of the assembly.
	/// </summary>
	/// <param name="prefix">The prefix.</param>
	/// <param name="nullPrefix">Whether the prefix is <see langword="null"/>, which has its own exception type.</param>
	[Theory]
	[InlineData(null, true)]
	[InlineData("", false)]
	[InlineData("   ", false)]
	public void Constructor_WithNoUsablePrefix_IsRefused(string? prefix, bool nullPrefix)
	{
		// Arrange
		ResourceAssembly assembly = new(("acme/a.template", "alpha"));

		// Act
		ArgumentException failure = nullPrefix
			? Assert.Throws<ArgumentNullException>(() => new EmbeddedTemplateSource(assembly, prefix!))
			: Assert.Throws<ArgumentException>(() => new EmbeddedTemplateSource(assembly, prefix!));

		// Assert
		Assert.Equal("resourcePrefix", failure.ParamName);
	}
}
