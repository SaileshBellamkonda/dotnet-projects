// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Unit tests for <see cref="CultureNames"/> and <see cref="KnownCultures"/>: normalizing culture names, walking up the parent
/// chain and telling from the name of a <c>.resx</c> file whether it holds translations, a misspelled culture or neutral text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CultureNameTests
{
	private static readonly KnownCultures _known = new(["de", "de-AT", "fr-FR", "fr", "en-US", "zh-Hans-CN", "es-419", "ja"]);

	#region TryNormalize

	/// <summary>
	/// Names are written with the casing .NET uses: language in lower case, script title-cased, region upper-cased.
	/// </summary>
	[Theory]
	[InlineData("de", "de")]
	[InlineData("DE", "de")]
	[InlineData("dE", "de")]
	[InlineData("fr-fr", "fr-FR")]
	[InlineData("FR-FR", "fr-FR")]
	[InlineData("en-us", "en-US")]
	[InlineData("zh-hans-cn", "zh-Hans-CN")]
	[InlineData("ZH-HANT-TW", "zh-Hant-TW")]
	[InlineData("sr-latn", "sr-Latn")]
	[InlineData("sr-Latn-RS", "sr-Latn-RS")]
	[InlineData("es-419", "es-419")]
	[InlineData("en-001", "en-001")]
	[InlineData("fil", "fil")]
	[InlineData("HAW", "haw")]
	[InlineData("ca-ES-valencia", "ca-ES-valencia")]
	[InlineData("CA-es-VALENCIA", "ca-ES-valencia")]
	[InlineData("de-DE-1996", "de-DE-1996")]
	public void TryNormalize_ValidName_ReturnsTheNetSpelling(string name, string expected)
	{
		// Arrange & Act
		bool normalized = CultureNames.TryNormalize(name, out string result);

		// Assert
		Assert.True(normalized);
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Names that cannot be a culture are rejected.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("d")]
	[InlineData("deutsch")]
	[InlineData("de_DE")]
	[InlineData("de--DE")]
	[InlineData("de-")]
	[InlineData("-de")]
	[InlineData("-")]
	[InlineData("de DE")]
	[InlineData("de.fr")]
	[InlineData("1e")]
	[InlineData("d1")]
	[InlineData("dé")]
	[InlineData("de-DÉ")]
	[InlineData("日本")]
	[InlineData("de-123456789")]
	[InlineData("de-abcdefghi")]
	[InlineData("de-DE-")]
	public void TryNormalize_InvalidName_ReturnsFalse(string name)
	{
		// Arrange & Act
		bool normalized = CultureNames.TryNormalize(name, out string result);

		// Assert
		Assert.False(normalized);
		Assert.Equal(string.Empty, result);
	}

	/// <summary>
	/// A subtag of exactly eight characters is the longest the format allows.
	/// </summary>
	[Fact]
	public void TryNormalize_EightCharacterSubtag_IsAccepted()
	{
		// Arrange & Act
		bool normalized = CultureNames.TryNormalize("de-abcdefgh", out string result);

		// Assert
		Assert.True(normalized);
		Assert.Equal("de-abcdefgh", result);
	}

	/// <summary>
	/// Normalizing a normalized name changes nothing.
	/// </summary>
	[Theory]
	[InlineData("zh-Hans-CN")]
	[InlineData("fr-FR")]
	[InlineData("de")]
	public void TryNormalize_IsIdempotent(string name)
	{
		// Arrange & Act
		bool normalized = CultureNames.TryNormalize(name, out string result);

		// Assert
		Assert.True(normalized);
		Assert.Equal(name, result);
	}

	#endregion

	#region Parent

	/// <summary>
	/// The parent drops the last subtag.
	/// </summary>
	[Theory]
	[InlineData("zh-Hans-CN", "zh-Hans")]
	[InlineData("zh-Hans", "zh")]
	[InlineData("de-AT", "de")]
	[InlineData("es-419", "es")]
	public void Parent_DropsTheLastSubtag(string name, string expected)
	{
		// Arrange & Act
		string? parent = CultureNames.Parent(name);

		// Assert
		Assert.Equal(expected, parent);
	}

	/// <summary>
	/// A name with a single subtag has no parent.
	/// </summary>
	[Theory]
	[InlineData("de")]
	[InlineData("fil")]
	public void Parent_OfALanguageOnly_IsNull(string name)
	{
		// Arrange & Act
		string? parent = CultureNames.Parent(name);

		// Assert
		Assert.Null(parent);
	}

	/// <summary>
	/// Following the parents reaches the language, longest name first.
	/// </summary>
	[Fact]
	public void Parent_Chain_EndsAtTheLanguage()
	{
		// Arrange
		List<string> expected = ["zh-Hans-CN", "zh-Hans", "zh"];
		List<string> chain = [];

		// Act
		for (string? current = "zh-Hans-CN"; current is not null; current = CultureNames.Parent(current))
		{
			chain.Add(current);
		}

		// Assert
		Assert.Equal(expected, chain);
	}

	#endregion

	#region Classify

	/// <summary>
	/// A file whose last dotted segment is a known culture is a culture file, whatever its base name, folder or extension case.
	/// </summary>
	[Theory]
	[InlineData("Messages.de.resx", "de")]
	[InlineData("Messages.de-AT.resx", "de-AT")]
	[InlineData("Messages.fr-fr.resx", "fr-FR")]
	[InlineData("Messages.zh-hans-cn.resx", "zh-Hans-CN")]
	[InlineData("Messages.DE.resx", "de")]
	[InlineData("Messages.de.RESX", "de")]
	[InlineData("MESSAGES.de.Resx", "de")]
	[InlineData("LogMessages.de.resx", "de")]
	[InlineData("Whatever.fr-FR.resx", "fr-FR")]
	[InlineData("a.b.de.resx", "de")]
	[InlineData("Resources.Home.de.resx", "de")]
	[InlineData("Behavior/Other/Whatever.fr-FR.resx", "fr-FR")]
	[InlineData("/project/Resources/Texts.de.resx", "de")]
	[InlineData("C:\\project\\Resources\\Texts.fr-FR.resx", "fr-FR")]
	[InlineData("a/b\\c/Texts.es-419.resx", "es-419")]
	[InlineData("..\\..\\Texts.ja.resx", "ja")]
	[InlineData("/Texts.en-US.resx", "en-US")]
	public void Classify_KnownCulture_IsACultureFile(string path, string expected)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, _known, out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.Culture, kind);
		Assert.Equal(expected, culture);
		Assert.Null(segment);
		Assert.False(unverified);
	}

	/// <summary>
	/// A last segment that is shaped like a culture but is not one the host knows is a misspelled culture, and the segment is
	/// returned as it was written.
	/// </summary>
	[Theory]
	[InlineData("Messages.zz.resx", "zz")]
	[InlineData("Messages.ZZ.resx", "ZZ")]
	[InlineData("Messages.xx-YY.resx", "xx-YY")]
	[InlineData("Messages.deu-DE.resx", "deu-DE")]
	[InlineData("Messages.app.resx", "app")]
	[InlineData("Messages.de-XX.resx", "de-XX")]
	[InlineData("Messages.de-DE-1996.resx", "de-DE-1996")]
	[InlineData("Typo.de-AT-x.resx", "de-AT-x")]
	[InlineData("Behavior/Typo.deu-DE.resx", "deu-DE")]
	[InlineData("a.b.zz.resx", "zz")]
	[InlineData("Resources.Sub.resx", "Sub")]
	public void Classify_ShapedButUnknown_IsAMisspelledCulture(string path, string expectedSegment)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, _known, out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.MisspelledCulture, kind);
		Assert.Null(culture);
		Assert.Equal(expectedSegment, segment);
		Assert.False(unverified);
	}

	/// <summary>
	/// A name without a culture shaped last segment is a neutral file: nothing before the segment, a segment that is too long or
	/// has other characters, a different extension, or no extension at all.
	/// </summary>
	[Theory]
	[InlineData("Messages.resx")]
	[InlineData("de.resx")]
	[InlineData("DE.RESX")]
	[InlineData(".de.resx")]
	[InlineData(".resx")]
	[InlineData("Resources.Home.resx")]
	[InlineData("Resources.Home.Index.resx")]
	[InlineData("Messages.Designer.resx")]
	[InlineData("Messages.deutsch.resx")]
	[InlineData("Messages.de_DE.resx")]
	[InlineData("Messages.d.resx")]
	[InlineData("Messages.1e.resx")]
	[InlineData("Messages..resx")]
	[InlineData("Messages.de-.resx")]
	[InlineData("Messages.de--DE.resx")]
	[InlineData("Messages.de.txt")]
	[InlineData("Messages.de")]
	[InlineData("Messages.de.resx.bak")]
	[InlineData("readme.txt")]
	[InlineData("")]
	[InlineData("/project/Messages.de.resx/")]
	[InlineData("/project/de/Messages.resx")]
	[InlineData("/project/Messages.de/Messages.resx")]
	public void Classify_WithoutACultureSegment_IsANeutralFile(string path)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, _known, out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.Neutral, kind);
		Assert.Null(culture);
		Assert.Null(segment);
		Assert.False(unverified);
	}

	/// <summary>
	/// Only the last segment counts: an earlier culture-like segment does not make a file a culture file, and a later
	/// non-culture one does not hide it.
	/// </summary>
	[Fact]
	public void Classify_OnlyTheLastSegmentCounts()
	{
		// Arrange & Act
		ResxKind earlier = CultureNames.Classify("Messages.de.Home.resx", _known, out string? earlierCulture, out _, out _);
		ResxKind both = CultureNames.Classify("Messages.fr-FR.de.resx", _known, out string? bothCulture, out _, out _);

		// Assert
		Assert.Equal(ResxKind.Neutral, earlier);
		Assert.Null(earlierCulture);
		Assert.Equal(ResxKind.Culture, both);
		Assert.Equal("de", bothCulture);
	}

	/// <summary>
	/// A host that knows no cultures (invariant globalization) can only check the shape of a name: a shaped segment is taken as a
	/// culture and the result says it is unverified. Names without a shaped segment are unaffected.
	/// </summary>
	[Theory]
	[InlineData("Messages.de.resx", "de")]
	[InlineData("Messages.zz.resx", "zz")]
	[InlineData("Messages.deu-DE.resx", "deu-DE")]
	[InlineData("Messages.fr-fr.resx", "fr-FR")]
	public void Classify_WithAnEmptyHostList_ChecksOnlyTheShape(string path, string expected)
	{
		// Arrange
		KnownCultures none = new([]);

		// Act
		ResxKind kind = CultureNames.Classify(path, none, out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.False(none.HasData);
		Assert.Equal(ResxKind.Culture, kind);
		Assert.Equal(expected, culture);
		Assert.Null(segment);
		Assert.True(unverified);
	}

	/// <summary>
	/// Neutral files stay neutral, and verified, when the host knows no cultures.
	/// </summary>
	[Theory]
	[InlineData("Messages.resx")]
	[InlineData("Resources.Home.resx")]
	[InlineData("de.resx")]
	[InlineData("readme.txt")]
	public void Classify_WithAnEmptyHostList_LeavesNeutralFilesNeutral(string path)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, new KnownCultures([]), out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.Neutral, kind);
		Assert.Null(culture);
		Assert.Null(segment);
		Assert.False(unverified);
	}

	/// <summary>
	/// A list holding only the invariant (empty) culture name is no list at all.
	/// </summary>
	[Fact]
	public void KnownCultures_WithOnlyTheInvariantName_HasNoData()
	{
		// Arrange & Act
		KnownCultures invariantOnly = new([string.Empty]);

		// Assert
		Assert.False(invariantOnly.HasData);
		Assert.False(invariantOnly.Contains(string.Empty));
	}

	/// <summary>
	/// Membership ignores case, since the host spells names one way and a file name another.
	/// </summary>
	[Fact]
	public void KnownCultures_Contains_IgnoresCase()
	{
		// Arrange & Act
		KnownCultures cultures = new(["de-AT", "ZH-hans"]);

		// Assert
		Assert.True(cultures.HasData);
		Assert.True(cultures.Contains("DE-at"));
		Assert.True(cultures.Contains("zh-Hans"));
		Assert.False(cultures.Contains("de"));
	}

	#endregion

	#region The host's own cultures

	/// <summary>
	/// The runtime this test runs on has culture data, which the host tests below depend on.
	/// </summary>
	[Fact]
	public void Host_HasCultureData()
	{
		// Arrange & Act
		bool hasData = KnownCultures.Host.HasData;

		// Assert
		Assert.True(hasData);
	}

	/// <summary>
	/// Well-known cultures are recognized by the real host list.
	/// </summary>
	[Theory]
	[InlineData("Messages.de.resx", "de")]
	[InlineData("Messages.de-DE.resx", "de-DE")]
	[InlineData("Messages.de-AT.resx", "de-AT")]
	[InlineData("Messages.fr-FR.resx", "fr-FR")]
	[InlineData("Messages.en-US.resx", "en-US")]
	[InlineData("Messages.ja-JP.resx", "ja-JP")]
	public void Classify_WithTheHostList_RecognizesWellKnownCultures(string path, string expected)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, KnownCultures.Host, out string? culture, out _, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.Culture, kind);
		Assert.Equal(expected, culture);
		Assert.False(unverified);
	}

	/// <summary>
	/// Names that are only shaped like cultures are misspelled with the real host list as well, although the runtime would
	/// create a custom culture for some of them.
	/// </summary>
	[Theory]
	[InlineData("Messages.zz.resx", "zz")]
	[InlineData("Messages.xx-YY.resx", "xx-YY")]
	[InlineData("Messages.deu-DE.resx", "deu-DE")]
	[InlineData("Messages.app.resx", "app")]
	public void Classify_WithTheHostList_RejectsNamesThatAreOnlyShapedLikeCultures(string path, string expectedSegment)
	{
		// Arrange & Act
		ResxKind kind = CultureNames.Classify(path, KnownCultures.Host, out string? culture, out string? segment, out bool unverified);

		// Assert
		Assert.Equal(ResxKind.MisspelledCulture, kind);
		Assert.Null(culture);
		Assert.Equal(expectedSegment, segment);
		Assert.False(unverified);
	}

	/// <summary>
	/// The host list is a list of real cultures, not the answer of <c>GetCultureInfo</c>, which on ICU hosts accepts any
	/// well-formed name.
	/// </summary>
	[Fact]
	public void Host_DoesNotContainNamesThatAreOnlyShapedLikeCultures()
	{
		// Arrange & Act
		KnownCultures host = KnownCultures.Host;

		// Assert
		Assert.True(host.Contains("de-DE"));
		Assert.False(host.Contains("zz"));
		Assert.False(host.Contains("xx-YY"));
		Assert.False(host.Contains(string.Empty));
	}

	#endregion

	#region GetFileName

	/// <summary>
	/// The last path segment is returned for either kind of separator.
	/// </summary>
	[Theory]
	[InlineData("a/b/c.txt", "c.txt")]
	[InlineData("a\\b\\c.txt", "c.txt")]
	[InlineData("a/b\\c.txt", "c.txt")]
	[InlineData("a\\b/c.txt", "c.txt")]
	[InlineData("c.txt", "c.txt")]
	[InlineData("/c.txt", "c.txt")]
	[InlineData("", "")]
	[InlineData("a/", "")]
	[InlineData("a\\", "")]
	public void GetFileName_ReturnsTheLastSegment(string path, string expected)
	{
		// Arrange & Act
		string fileName = CultureNames.GetFileName(path);

		// Assert
		Assert.Equal(expected, fileName);
	}

	#endregion
}
