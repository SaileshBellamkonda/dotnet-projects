// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;

namespace GoldBull.TextExtract.Library;

/// <summary>
/// Tests of what happens when the template source of a <see cref="TemplateLibrary"/> throws (sections 8.7 and 8.9): the exception
/// reaches the caller as it is, nothing is cached for the call that threw, and the next call asks the source again; the vector
/// E.LIBRARY-4.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LibraryExceptionTests
{
	private const string FLAKY = """
		textextract 1
		field ID `\d+`
		state Start
				match `{{ID}}` then emit
		""";

	/// <summary>E.LIBRARY-4: the source throws the first time; the exception reaches the caller, the next lookup asks again and succeeds, the third is cached.</summary>
	[Fact]
	public void Find_ELibrary4_SourceThrowsOnce_IsNotCached()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("flaky", FLAKY).ThrowOnFirstCall("flaky");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses flaky");

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => library.Find("p", "c"));
		LibraryLookup second = library.Find("p", "c")!;
		LibraryLookup third = library.Find("p", "c")!;

		// Assert
		Assert.Contains("flaky", exception.Message, StringComparison.Ordinal);
		Assert.True(second.Succeeded, Describe(second.Diagnostics));
		Assert.Equal("flaky", second.Set!.Name);
		Assert.Empty(second.Diagnostics);
		Assert.True(third.Succeeded);
		Assert.Equal("flaky", third.Set!.Name);
		Assert.Empty(third.Diagnostics);
		Assert.Same(second.Set, third.Set);
		Assert.Equal(["flaky", "flaky"], source.Calls.ToArray());
	}

	/// <summary>The exception of the source is not wrapped, not replaced and not turned into a diagnostic.</summary>
	[Fact]
	public void Find_SourceThrows_TheExceptionIsTheSourcesOwn()
	{
		// Arrange
		InvalidOperationException thrown = new("boom");
		TemplateCatalog catalog = TemplateCatalog.Parse("catalog 1\nentry `p` `c` uses t\n").Catalog!;
		TemplateLibrary library = new(catalog, _ => throw thrown);

		// Act
		InvalidOperationException fromFind = Assert.Throws<InvalidOperationException>(() => library.Find("p", "c"));
		InvalidOperationException fromGet = Assert.Throws<InvalidOperationException>(() => library.GetTemplate("t"));

		// Assert
		Assert.Same(thrown, fromFind);
		Assert.Same(thrown, fromGet);
	}

	/// <summary>The same for <c>GetTemplate</c>: the exception reaches the caller, nothing is cached, the next call asks again.</summary>
	[Fact]
	public void GetTemplate_SourceThrowsOnce_IsNotCached()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("flaky", FLAKY).ThrowOnFirstCall("flaky");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses flaky");

		// Act
		Assert.Throws<InvalidOperationException>(() => library.GetTemplate("flaky"));
		TemplateParseResult second = library.GetTemplate("flaky");
		TemplateParseResult third = library.GetTemplate("flaky");

		// Assert
		Assert.True(second.Succeeded, Describe(second.Diagnostics));
		Assert.Same(second.Template, third.Template);
		Assert.Equal(["flaky", "flaky"], source.Calls.ToArray());
	}

	/// <summary>When the second name of an entry throws, the first one has been read and stays cached: only the name that threw is asked for again.</summary>
	[Fact]
	public void Find_SecondNameThrows_OnlyThatNameIsAskedForAgain()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("steady", KEYED_ID_NAME).Add("flaky", KEYED_ID_IP).ThrowOnFirstCall("flaky");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses steady, flaky");

		// Act
		Assert.Throws<InvalidOperationException>(() => library.Find("p", "c"));
		LibraryLookup lookup = library.Find("p", "c")!;

		// Assert
		Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
		Assert.Equal("steady:flaky", lookup.Set!.Name);
		Assert.Equal(1, source.CountOf("steady"));
		Assert.Equal(2, source.CountOf("flaky"));
	}

	/// <summary>A source that keeps throwing keeps throwing to the caller: nothing is remembered about the failure.</summary>
	[Fact]
	public void Find_SourceThatAlwaysThrows_ThrowsEveryTime()
	{
		// Arrange
		int calls = 0;
		TemplateCatalog catalog = TemplateCatalog.Parse("catalog 1\nentry `p` `c` uses t\n").Catalog!;
		TemplateLibrary library = new(
			catalog,
			name =>
			{
				calls++;
				throw new InvalidOperationException("always " + name);
			});

		// Act & Assert
		for (int i = 1; i <= 3; i++)
		{
			Assert.Throws<InvalidOperationException>(() => library.Find("p", "c"));
			Assert.Equal(i, calls);
		}
	}

	/// <summary>After an exception the library still works for other names, and for the name once the source behaves.</summary>
	[Fact]
	public void Library_AfterAnException_StillServesOtherNames()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("flaky", FLAKY).Add("steady", FLAKY).ThrowOnFirstCall("flaky");
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses flaky");

		// Act
		Assert.Throws<InvalidOperationException>(() => library.GetTemplate("flaky"));
		TemplateParseResult other = library.GetTemplate("steady");
		LibraryLookup lookup = library.Find("p", "c")!;

		// Assert
		Assert.True(other.Succeeded);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>An exception of the source is the caller's exception also for a type other than the common ones, and its stack is kept.</summary>
	[Fact]
	public void Find_SourceThrowsADifferentException_ReachesTheCallerWithItsType()
	{
		// Arrange
		TemplateCatalog catalog = TemplateCatalog.Parse("catalog 1\nentry `p` `c` uses t\n").Catalog!;
		TemplateLibrary library = new(catalog, _ => throw new FormatException("bad template store"));

		// Act
		FormatException exception = Assert.Throws<FormatException>(() => library.Find("p", "c"));

		// Assert
		Assert.Equal("bad template store", exception.Message);
		Assert.NotNull(exception.StackTrace);
	}
}
