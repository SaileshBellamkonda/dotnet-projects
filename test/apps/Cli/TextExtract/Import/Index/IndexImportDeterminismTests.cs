// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;
using static GoldBull.Apps.Cli.TextExtract.Harness.ExtractionSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the determinism of the conversion (section 3.8 of docs/dev/textextract/converter-spec.md): the same input and options give byte-identical output, whatever the
/// culture, the earlier conversions and the threads; no clock, no environment, no randomness, no state.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportDeterminismTests
{
	private const string GOOD = "# top\r\n  Template , HOSTNAME,Platform,Command \r\n\r\nquark_sw_dump_flash.textfsm, .*, quark_sw, dump[[ing]] fl[[ash]]\r\na.textfsm:b.textfsm, .*^, (hp|aruba)_procurve, show a{,2}$\r\n";

	private const string BAD = "# top\nTemplate, Hostname, Platform, Command\nx.textfsm, core, p, c\ny.textfsm, .*, p, sh[[ow\nz.textfsm, .*, (p, c\n";

	/// <summary>Legacy indexes of several outcomes.</summary>
	public static TheoryData<string> Indexes => new()
	{
		GOOD,
		BAD,
		string.Empty,
		HEADER_LINE + "\n",
		"x\n",
	};

	private static string Summarize(ImportResult result)
	{
		return (result.Succeeded ? "ok" : "failed") + "|" + (result.Text ?? "<null>") + "|" + string.Join(";", result.Diagnostics.Select(static diagnostic => diagnostic.ToString()));
	}

	/// <summary>Converting the same input twice gives byte-identical text and the same diagnostics, with and without the notice.</summary>
	/// <param name="legacy">The legacy index.</param>
	[Theory]
	[MemberData(nameof(Indexes))]
	public void Convert_SameInputTwice_GivesIdenticalResults(string legacy)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(legacy);

		// Act
		ImportResult first = ConvertIndex(legacy, Options(includeNotice: true));
		ImportResult second = ConvertIndex(legacy, Options(includeNotice: true));
		ImportResult third = ConvertIndex(legacy, Options(includeNotice: false));
		ImportResult fourth = ConvertIndex(legacy, Options(includeNotice: false));

		// Assert
		Assert.Equal(Summarize(first), Summarize(second));
		Assert.Equal(Summarize(third), Summarize(fourth));
		Assert.Equal(first.Text, second.Text);
		Assert.Equal(Render(first.Diagnostics), Render(second.Diagnostics));
		if (first.Text is not null)
		{
			Assert.Equal(Encoding.UTF8.GetBytes(first.Text), Encoding.UTF8.GetBytes(second.Text!));
		}
	}

	/// <summary>Options that are equal but are different objects give the same result.</summary>
	[Fact]
	public void Convert_EqualOptionsOfDifferentInstances_GiveTheSameResult()
	{
		// Arrange
		ImportOptions one = Options(includeNotice: true);
		ImportOptions two = Options(includeNotice: true) with { CatalogLimits = CatalogOptions.Default with { MaxEntries = 20_000 } };

		// Act
		ImportResult first = ConvertIndex(GOOD, one);
		ImportResult second = ConvertIndex(GOOD, two);

		// Assert
		Assert.Equal(one, two);
		Assert.Equal(Summarize(first), Summarize(second));
	}

	/// <summary>The result does not depend on the culture of the thread.</summary>
	/// <param name="culture">The name of the culture.</param>
	[Theory]
	[InlineData("tr-TR")]
	[InlineData("de-DE")]
	[InlineData("ar-SA")]
	[InlineData("ja-JP")]
	public void Convert_UnderAnotherCulture_GivesTheSameResult(string culture)
	{
		// Arrange
		CultureInfo other = CultureOrInvariant(culture);
		if (ReferenceEquals(other, CultureInfo.InvariantCulture))
		{
			Assert.Skip("The culture " + culture + " is not available on this platform.");
		}

		string expectedGood = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));
		string expectedBad = Summarize(ConvertIndex(BAD, Options(includeNotice: true)));
		CultureInfo previous = CultureInfo.CurrentCulture;
		CultureInfo previousUi = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = other;
			CultureInfo.CurrentUICulture = other;

			// Act
			string good = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));
			string bad = Summarize(ConvertIndex(BAD, Options(includeNotice: true)));

			// Assert
			Assert.Equal(expectedGood, good);
			Assert.Equal(expectedBad, bad);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
			CultureInfo.CurrentUICulture = previousUi;
		}
	}

	/// <summary>The header is compared without a culture: capital letters that a Turkish culture would map differently still match.</summary>
	[Fact]
	public void Convert_UnderTheTurkishCulture_HeaderComparisonIgnoresTheCulture()
	{
		// Arrange
		CultureInfo turkish = CultureOrInvariant("tr-TR");
		if (ReferenceEquals(turkish, CultureInfo.InvariantCulture))
		{
			Assert.Skip("The culture tr-TR is not available on this platform.");
		}

		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = turkish;

			// Act
			ImportResult upper = ConvertIndex("TEMPLATE, HOSTNAME, PLATFORM, COMMAND\nx.textfsm, .*, p, c\n");
			ImportResult mixed = ConvertIndex("Template, Hostname, Platform, Command\nx.textfsm, .*, P, C\n");

			// Assert
			AssertConverted(upper, "catalog 1\n\nentry `p` `c` uses x\n");
			AssertConverted(mixed, "catalog 1\n\nentry `P` `C` uses x\n");
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>Earlier conversions leave nothing behind: an input converted after others gives what it gave first.</summary>
	[Fact]
	public void Convert_AfterOtherConversions_GivesTheSameResultAsBefore()
	{
		// Arrange
		string before = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));

		// Act
		_ = ConvertIndex(BAD, Options(includeNotice: true));
		_ = ConvertIndex(string.Empty, Options(includeNotice: false));
		_ = ConvertIndex(HEADER_LINE + "\nq.textfsm, .*, z, y[[x]]\n", Options(includeNotice: true));
		string after = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));

		// Assert
		Assert.Equal(before, after);
	}

	/// <summary>Conversions on many threads at once give the same result as one on a single thread (no shared mutable state).</summary>
	[Fact]
	public void Convert_OnManyThreads_GivesTheSameResult()
	{
		// Arrange
		string expectedGood = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));
		string expectedBad = Summarize(ConvertIndex(BAD, Options(includeNotice: true)));
		string[] good = new string[64];
		string[] bad = new string[64];

		// Act
		Parallel.For(0, good.Length, index =>
		{
			good[index] = Summarize(ConvertIndex(GOOD, Options(includeNotice: true)));
			bad[index] = Summarize(ConvertIndex(BAD, Options(includeNotice: true)));
		});

		// Assert
		Assert.All(good, actual => Assert.Equal(expectedGood, actual));
		Assert.All(bad, actual => Assert.Equal(expectedBad, actual));
	}

	/// <summary>The numbers in the message of TX0001 are written in plain digits whatever the culture.</summary>
	/// <param name="culture">The name of the culture.</param>
	[Theory]
	[InlineData("de-DE")]
	[InlineData("ar-SA")]
	[InlineData("fa-IR")]
	[InlineData("hi-IN")]
	public void Convert_SizeMessage_UsesPlainDigitsUnderAnotherCulture(string culture)
	{
		// Arrange
		CultureInfo other = CultureOrInvariant(culture);
		if (ReferenceEquals(other, CultureInfo.InvariantCulture))
		{
			Assert.Skip("The culture " + culture + " is not available on this platform.");
		}

		string legacy = new('#', 1234567);
		ImportOptions options = Options() with { CatalogLimits = CatalogOptions.Default with { MaxCatalogChars = 1000000 } };
		CultureInfo previous = CultureInfo.CurrentCulture;
		CultureInfo previousUi = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = other;
			CultureInfo.CurrentUICulture = other;

			// Act
			ImportResult result = ConvertIndex(legacy, options);

			// Assert
			AssertRejected(result, "TX0001 1:1");
			Assert.Equal("The text has 1234567 characters; the limit is 1000000.", Assert.Single(result.Diagnostics).Message);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
			CultureInfo.CurrentUICulture = previousUi;
		}
	}
}
