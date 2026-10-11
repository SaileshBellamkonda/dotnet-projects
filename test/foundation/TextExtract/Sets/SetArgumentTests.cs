// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the arguments of <see cref="TemplateSet.Create(string, IReadOnlyList{TextExtractTemplate}, IReadOnlyList{string}?)"/> and of the
/// extraction methods of a set (sections 8.4, 8.6 and 8.9): which problem is which exception, in which order, and that nothing is read
/// from a reader before the arguments are known to be good.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class SetArgumentTests
{
	/// <summary>The limits of the extraction options, by name.</summary>
	public static TheoryData<string> LimitNames => new() { "MaxInputChars", "MaxLineChars", "MaxRecords" };

	/// <summary>The texts of a blank name: the empty text and several kinds of white space.</summary>
	public static TheoryData<string> BlankTexts => new() { string.Empty, " ", "   ", "\t", "\n", " \t \r\n " };

	private static TextExtractTemplate First => Compile(KEYED_ID_NAME);

	private static TextExtractTemplate Second => Compile(KEYED_ID_IP);

	private static void AssertNamesTheParameter(ArgumentException exception, string parameter)
	{
		bool named = string.Equals(exception.ParamName, parameter, StringComparison.Ordinal)
			|| exception.Message.Contains(parameter, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + parameter + "': " + exception.Message);
	}

	private static ExtractOptions WithLimit(string name, int value)
	{
		return name switch
		{
			"MaxInputChars" => With(ExtractLimits.Default with { MaxInputChars = value }),
			"MaxLineChars" => With(ExtractLimits.Default with { MaxLineChars = value }),
			"MaxRecords" => With(ExtractLimits.Default with { MaxRecords = value }),
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown limit."),
		};
	}

	private static TemplateSet TwoTemplateSet()
	{
		return TemplateSet.Create("set", [First, Second], ["first", "second"]).Set!;
	}

	private static TemplateSet OneTemplateSet()
	{
		return TemplateSet.Create("set", [First], ["only"]).Set!;
	}

	/// <summary>A null name is an <see cref="ArgumentNullException"/> naming <c>name</c>.</summary>
	[Fact]
	public void Create_NullName_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TemplateSet.Create(null!, [First]));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>A null list of templates is an <see cref="ArgumentNullException"/> naming <c>templates</c>.</summary>
	[Fact]
	public void Create_NullTemplates_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TemplateSet.Create("x", null!));

		// Assert
		Assert.Equal("templates", exception.ParamName);
	}

	/// <summary>The null checks come first: a blank name together with a null list of templates is the null exception.</summary>
	[Fact]
	public void Create_BlankNameAndNullTemplates_ThrowsArgumentNullExceptionFirst()
	{
		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => TemplateSet.Create(" ", null!));
		Assert.Throws<ArgumentNullException>(() => TemplateSet.Create(null!, null!));
	}

	/// <summary>An empty or blank name is an <see cref="ArgumentException"/> naming <c>name</c>, not the null exception and not a diagnostic.</summary>
	/// <param name="name">The blank name.</param>
	[Theory]
	[MemberData(nameof(BlankTexts))]
	public void Create_BlankName_ThrowsArgumentException(string name)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSet.Create(name, [First]));

		// Assert
		AssertNamesTheParameter(exception, "name");
	}

	/// <summary>The name is checked even when there is no template: the empty list is a diagnostic, but a blank name is an exception.</summary>
	[Fact]
	public void Create_BlankNameWithNoTemplates_StillThrowsArgumentException()
	{
		// Act & Assert
		Assert.Throws<ArgumentException>(() => TemplateSet.Create(string.Empty, []));
	}

	/// <summary>A null template in the list is an <see cref="ArgumentException"/> naming <c>templates</c>.</summary>
	[Fact]
	public void Create_NullTemplateElement_ThrowsArgumentException()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, null!]));

		// Assert
		AssertNamesTheParameter(exception, "templates");
	}

	/// <summary>A null element of the names is an <see cref="ArgumentException"/> naming <c>templateNames</c>.</summary>
	[Fact]
	public void Create_NullNameElement_ThrowsArgumentException()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, Second], ["first", null!]));

		// Assert
		AssertNamesTheParameter(exception, "templateNames");
	}

	/// <summary>An empty or blank element of the names is an <see cref="ArgumentException"/> naming <c>templateNames</c>.</summary>
	/// <param name="blank">The blank name.</param>
	[Theory]
	[MemberData(nameof(BlankTexts))]
	public void Create_BlankNameElement_ThrowsArgumentException(string blank)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, Second], ["first", blank]));

		// Assert
		AssertNamesTheParameter(exception, "templateNames");
	}

	/// <summary>Names whose number differs from that of the templates are an <see cref="ArgumentException"/> naming <c>templateNames</c>, whether they are too few or too many.</summary>
	[Fact]
	public void Create_NamesOfAnotherLength_ThrowsArgumentException()
	{
		// Act
		ArgumentException tooFew = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, Second], ["first"]));
		ArgumentException tooMany = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, Second], ["first", "second", "third"]));
		ArgumentException none = Assert.Throws<ArgumentException>(() => TemplateSet.Create("x", [First, Second], []));

		// Assert
		AssertNamesTheParameter(tooFew, "templateNames");
		AssertNamesTheParameter(tooMany, "templateNames");
		AssertNamesTheParameter(none, "templateNames");
	}

	/// <summary>A null list of names is no problem: it makes an unnamed set.</summary>
	[Fact]
	public void Create_NullNames_MakesAnUnnamedSet()
	{
		// Act
		TemplateSetResult result = TemplateSet.Create("x", [First, Second], null);

		// Assert
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Set);
	}

	/// <summary>Names that look alike are not an error: the set does not require its names to be unique.</summary>
	[Fact]
	public void Create_NamesGiven_AreNotRequiredToBeDifferentFromTheSetName()
	{
		// Act
		TemplateSetResult result = TemplateSet.Create("first", [First, Second], ["first", "second"]);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal("first", result.Set!.Name);
	}

	/// <summary>A null text is an <see cref="ArgumentNullException"/> naming <c>text</c>.</summary>
	[Fact]
	public void Extract_NullString_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateSet set = TwoTemplateSet();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => set.Extract((string)null!));

		// Assert
		Assert.Equal("text", exception.ParamName);
	}

	/// <summary>A null reader is an <see cref="ArgumentNullException"/> naming <c>reader</c>.</summary>
	[Fact]
	public void Extract_NullReader_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateSet set = TwoTemplateSet();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => set.Extract((TextReader)null!));

		// Assert
		Assert.Equal("reader", exception.ParamName);
	}

	/// <summary>A null reader makes <c>ExtractAsync</c> fail with <see cref="ArgumentNullException"/>, for a set of several templates and for a set of one.</summary>
	[Fact]
	public async Task ExtractAsync_NullReader_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateSet two = TwoTemplateSet();
		TemplateSet one = OneTemplateSet();

		// Act
		ArgumentNullException fromTwo = await Assert.ThrowsAsync<ArgumentNullException>(() => two.ExtractAsync(null!));
		ArgumentNullException fromOne = await Assert.ThrowsAsync<ArgumentNullException>(() => one.ExtractAsync(null!));

		// Assert
		Assert.Equal("reader", fromTwo.ParamName);
		Assert.Equal("reader", fromOne.ParamName);
	}

	/// <summary>The null checks of a set of one template are those of a set of several.</summary>
	[Fact]
	public void Extract_SetOfOneTemplate_NullArguments_ThrowArgumentNullException()
	{
		// Arrange
		TemplateSet set = OneTemplateSet();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => set.Extract((string)null!));
		Assert.Throws<ArgumentNullException>(() => set.Extract((TextReader)null!));
	}

	/// <summary>A limit of zero or less is an <see cref="ArgumentOutOfRangeException"/> naming the property, for every input form of a set of several templates.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_NonPositiveLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TemplateSet set = TwoTemplateSet();

		// Act & Assert
		foreach (int value in (int[])[0, -1, int.MinValue])
		{
			ExtractOptions options = WithLimit(name, value);
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract("1 a\n", options)), name);
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract("1 a\n".AsSpan(), options)), name);
			using StringReader reader = new("1 a\n");
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract(reader, options)), name);
		}
	}

	/// <summary>The same for a set of one template.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_SetOfOneTemplate_NonPositiveLimit_ThrowsArgumentOutOfRange(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TemplateSet set = OneTemplateSet();
		ExtractOptions options = WithLimit(name, 0);

		// Act & Assert
		AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract("1 a\n", options)), name);
		AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract("1 a\n".AsSpan(), options)), name);
	}

	/// <summary>An invalid limit is refused before any work: a reader is not read at all, by a set of several templates or of one, in either form.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public async Task Extract_InvalidLimitWithReader_DoesNotReadTheReader(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		ExtractOptions options = WithLimit(name, -3);
		foreach (TemplateSet set in (TemplateSet[])[TwoTemplateSet(), OneTemplateSet()])
		{
			using ObservedReader synchronous = new("1 a\n2 b\n");
			using ObservedReader asynchronous = new("1 a\n2 b\n");

			// Act
			Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract(synchronous, options));
			await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => set.ExtractAsync(asynchronous, options));

			// Assert
			Assert.Equal(0, synchronous.LinesReturned);
			Assert.Equal(0, asynchronous.LinesReturned);
			Assert.Equal("1 a\n2 b\n", await synchronous.ReadToEndAsync(TestContext.Current.CancellationToken));
		}
	}

	/// <summary>The null check comes before the check of the options.</summary>
	[Fact]
	public void Extract_NullTextAndInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Arrange
		TemplateSet set = TwoTemplateSet();
		ExtractOptions invalid = WithLimit("MaxRecords", 0);

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => set.Extract((string)null!, invalid));
		Assert.Throws<ArgumentNullException>(() => set.Extract((TextReader)null!, invalid));
	}

	/// <summary>The smallest valid limit is 1 and the largest the range of the type.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_LimitsOfOneAndMaxInt_AreValid(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TemplateSet set = TwoTemplateSet();

		// Act & Assert
		_ = set.Extract(string.Empty, WithLimit(name, 1));
		_ = set.Extract(string.Empty, WithLimit(name, int.MaxValue));
	}

	/// <summary>Null options mean the defaults; the options passed are not changed.</summary>
	[Fact]
	public void Extract_NullOptions_MeansTheDefaults()
	{
		// Arrange
		TemplateSet set = TwoTemplateSet();
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 7 });

		// Act
		ExtractResult withNull = set.Extract("1 a\n", null);
		ExtractResult withDefault = set.Extract("1 a\n", ExtractOptions.Default);
		_ = set.Extract("1 a\n", options);

		// Assert
		AssertSameResult(withDefault, withNull);
		Assert.Equal(7, options.Limits.MaxRecords);
		Assert.Equal(100_000, ExtractOptions.Default.Limits.MaxRecords);
	}

	/// <summary>A limit is applied to the set: the record limit of 1 refuses a base of two records.</summary>
	[Fact]
	public void Extract_RecordLimit_IsAppliedToTheTemplatesOfTheSet()
	{
		// Arrange
		TemplateSet set = TwoTemplateSet();

		// Act
		ExtractResult result = set.Extract("1 a\n2 b\n", WithLimit("MaxRecords", 1));

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal("TX1004", Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Code);
	}

	private static void AssertNamesTheProperty(ArgumentOutOfRangeException exception, string property)
	{
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
	}
}
