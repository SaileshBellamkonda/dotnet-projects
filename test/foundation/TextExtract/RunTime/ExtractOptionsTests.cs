// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>Tests of <see cref="ExtractOptions"/> and <see cref="ExtractLimits"/>: defaults, overriding, validation and the trace setting (sections 7.3, 8.4 and 8.9).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class ExtractOptionsTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	/// <summary>The names of the three extraction limits.</summary>
	public static TheoryData<string> LimitNames => new() { "MaxInputChars", "MaxLineChars", "MaxRecords" };

	private static ExtractLimits WithLimit(string name, int value)
	{
		return name switch
		{
			"MaxInputChars" => ExtractLimits.Default with { MaxInputChars = value },
			"MaxLineChars" => ExtractLimits.Default with { MaxLineChars = value },
			"MaxRecords" => ExtractLimits.Default with { MaxRecords = value },
			_ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown limit."),
		};
	}

	private static void AssertNamesTheProperty(ArgumentOutOfRangeException exception, string property)
	{
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
	}

	/// <summary>The default limits are those of section 7.3 of the TextExtract specification.</summary>
	[Fact]
	public void Default_Limits_AreThoseOfTheSpecification()
	{
		// Act
		ExtractLimits limits = ExtractLimits.Default;

		// Assert
		Assert.Equal(33_554_432, limits.MaxInputChars);
		Assert.Equal(65_536, limits.MaxLineChars);
		Assert.Equal(100_000, limits.MaxRecords);
	}

	/// <summary>The default options hold the default limits, and a new instance is equal to the default (records compare by value).</summary>
	[Fact]
	public void Default_Options_HoldTheDefaultLimits()
	{
		// Act & Assert
		Assert.Equal(ExtractLimits.Default, ExtractOptions.Default.Limits);
		Assert.Equal(ExtractOptions.Default, new ExtractOptions());
		Assert.Equal(ExtractLimits.Default, new ExtractLimits());
	}

	/// <summary>A limit is overridden with a <c>with</c> expression, which leaves the other limits at their defaults and the default instance unchanged.</summary>
	[Fact]
	public void With_OneLimit_OverridesItAlone()
	{
		// Act
		ExtractLimits limits = ExtractLimits.Default with { MaxLineChars = 7 };

		// Assert
		Assert.Equal(7, limits.MaxLineChars);
		Assert.Equal(ExtractLimits.Default.MaxInputChars, limits.MaxInputChars);
		Assert.Equal(ExtractLimits.Default.MaxRecords, limits.MaxRecords);
		Assert.Equal(65_536, ExtractLimits.Default.MaxLineChars);
	}

	/// <summary>A trace setting is part of the value of the options, and options are valid with a trace that has a positive limit.</summary>
	[Fact]
	public void With_Trace_IsPartOfTheOptionsAndValid()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions traced = ExtractOptions.Default with { Trace = ExtractTraceOptions.Default };

		// Act
		ExtractResult result = template.Extract("1\n", traced);

		// Assert
		Assert.NotEqual(ExtractOptions.Default, traced);
		Assert.Equal(traced, ExtractOptions.Default with { Trace = new ExtractTraceOptions() });
		Assert.Null(ExtractOptions.Default.Trace);
		Assert.True(result.Succeeded);
	}

	/// <summary>A limit of zero or less throws <see cref="ArgumentOutOfRangeException"/> naming the property, for every limit and every input form, before any work.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_NonPositiveLimit_ThrowsArgumentOutOfRangeNamingTheProperty(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TextExtractTemplate template = Compile(NUMBERS);

		// Act & Assert
		foreach (int value in (int[])[0, -1, int.MinValue])
		{
			ExtractOptions options = With(WithLimit(name, value));
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract("1\n", options)), name);
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract("1\n".AsSpan(), options)), name);
			using StringReader reader = new("1\n");
			AssertNamesTheProperty(Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract(reader, options)), name);
		}
	}

	/// <summary>An invalid limit is refused before any work: a reader is not read at all, also for the empty text.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_InvalidLimitWithReader_DoesNotReadTheReader(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(WithLimit(name, 0));
		using ObservedReader reader = new("1\n2\n3\n");

		// Act
		Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract(reader, options));

		// Assert
		Assert.Equal(0, reader.LinesReturned);
		Assert.Equal("1\n2\n3\n", reader.ReadToEnd());
		Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract(string.Empty, options));
	}

	/// <summary>An invalid limit makes <c>ExtractAsync</c> fail with <see cref="ArgumentOutOfRangeException"/> before the reader is read.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public async Task ExtractAsync_InvalidLimit_ThrowsBeforeReading(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(WithLimit(name, -5));
		using ObservedReader reader = new("1\n2\n");

		// Act
		ArgumentOutOfRangeException exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => template.ExtractAsync(reader, options));

		// Assert
		AssertNamesTheProperty(exception, name);
		Assert.Equal(0, reader.LinesReturned);
	}

	/// <summary>The smallest valid limit is 1 and the largest is the range of the type.</summary>
	/// <param name="name">The limit.</param>
	[Theory]
	[MemberData(nameof(LimitNames))]
	public void Extract_LimitsOfOneAndMaxInt_AreValid(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult atMaximum = template.Extract("1\n", With(WithLimit(name, int.MaxValue)));
		ExtractResult atMinimum = template.Extract(string.Empty, With(WithLimit(name, 1)));

		// Assert
		Assert.True(atMaximum.Succeeded);
		Assert.Single(atMaximum.Records);
		Assert.True(atMinimum.Succeeded);
		Assert.Empty(atMinimum.Records);
	}

	/// <summary><see langword="null"/> options mean the defaults, for every form.</summary>
	[Fact]
	public void Extract_NullOptions_MeansTheDefaults()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		const string TEXT = "1\n2\nx\n3\n";

		// Act
		ExtractResult implicitDefaults = template.Extract(TEXT);
		ExtractResult nullOptions = template.Extract(TEXT, null);
		ExtractResult explicitDefaults = template.Extract(TEXT, ExtractOptions.Default);

		// Assert
		AssertSameResult(implicitDefaults, nullOptions);
		AssertSameResult(implicitDefaults, explicitDefaults);
		foreach (InputForm form in AllForms())
		{
			AssertSameResult(implicitDefaults, RunForm(template, TEXT, form, null));
		}
	}

	/// <summary>A null argument is refused before the options are looked at.</summary>
	[Fact]
	public void Extract_NullTextAndInvalidOptions_ThrowsArgumentNullFirst()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions invalid = With(ExtractLimits.Default with { MaxRecords = 0 });

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => template.Extract((string)null!, invalid));
		Assert.Throws<ArgumentNullException>(() => template.Extract((TextReader)null!, invalid));
	}

	/// <summary>The options are shared between calls and never changed by an extraction.</summary>
	[Fact]
	public void Extract_SharedOptions_AreNotChanged()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 2, MaxLineChars = 10, MaxInputChars = 100 });
		ExtractOptions copy = options with { };

		// Act
		_ = template.Extract("1\n2\n", options);
		_ = template.Extract("1\n2\n3\n", options);

		// Assert
		Assert.Equal(copy, options);
		Assert.Equal(2, options.Limits.MaxRecords);
	}
}
