// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LogCulture"/>: the process-wide log culture, the cultures derived from it and the AppContext seeding.
/// </summary>
/// <remarks>
/// <para>
/// The static initializer that reads the AppContext switch runs once per process, so the seeding is tested through the private
/// <c>ReadAppContextCulture</c> method. Every test restores <see cref="LogCulture.Current"/>, the ambient cultures and the
/// AppContext data, and the class belongs to <see cref="LogCultureCollectionDefinition"/> so it never overlaps another test
/// that touches that state.
/// </para>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Setting and clearing <see cref="LogCulture.Current"/></item>
///   <item>Deriving <see cref="LogCulture.MessageCulture"/> and <see cref="LogCulture.FormatCulture"/></item>
///   <item>Reading the AppContext switch: names, instances and unusable values</item>
///   <item>Concurrent reads and writes</item>
/// </list>
/// </para>
/// </remarks>
[Collection(LogCultureCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LogCultureTests
{
	private static readonly MethodInfo _readAppContextCulture = typeof(LogCulture).GetMethod("ReadAppContextCulture", BindingFlags.NonPublic | BindingFlags.Static)!;

	/// <summary>
	/// Runs the private seeding method against an AppContext switch holding <paramref name="value"/> and restores everything afterwards.
	/// </summary>
	/// <param name="value">The data to store under <see cref="LogCulture.APP_CONTEXT_SWITCH"/>.</param>
	/// <returns>The culture the method returned.</returns>
	private static CultureInfo? ReadWithSwitch(object? value)
	{
		// The static initializer must have run before the switch is changed, or it would seed Current with the test value.
		RuntimeHelpers.RunClassConstructor(typeof(LogCulture).TypeHandle);

		object? original = AppContext.GetData(LogCulture.APP_CONTEXT_SWITCH);
		CultureInfo? originalCurrent = LogCulture.Current;

		try
		{
			AppContext.SetData(LogCulture.APP_CONTEXT_SWITCH, value);

			return (CultureInfo?)_readAppContextCulture.Invoke(null, null);
		}
		finally
		{
			AppContext.SetData(LogCulture.APP_CONTEXT_SWITCH, original);
			LogCulture.Current = originalCurrent;
		}
	}

	#region Constants

	/// <summary>
	/// Verifies that the AppContext switch has the documented name.
	/// </summary>
	[Fact]
	public void AppContextSwitch_HasTheDocumentedName()
	{
		// Assert
		Assert.Equal("GoldBull.Logging.Culture", LogCulture.APP_CONTEXT_SWITCH);
	}

	#endregion

	#region Current

	/// <summary>
	/// Verifies that <see cref="LogCulture.Current"/> returns the culture assigned to it.
	/// </summary>
	[Fact]
	public void Current_WhenSet_ReturnsTheAssignedCulture()
	{
		// Arrange
		using CultureScope scope = new();
		CultureInfo culture = CultureInfo.GetCultureInfo("de-DE");

		// Act
		LogCulture.Current = culture;

		// Assert
		Assert.Same(culture, LogCulture.Current);
	}

	/// <summary>
	/// Verifies that assigning <see langword="null"/> clears <see cref="LogCulture.Current"/>.
	/// </summary>
	[Fact]
	public void Current_WhenCleared_ReturnsNull()
	{
		// Arrange
		using CultureScope scope = new(logCulture: "fr-FR");

		// Act
		LogCulture.Current = null;

		// Assert
		Assert.Null(LogCulture.Current);
	}

	#endregion

	#region MessageCulture and FormatCulture

	/// <summary>
	/// Verifies that <see cref="LogCulture.MessageCulture"/> is <see cref="LogCulture.Current"/> when one is set, whatever the
	/// ambient UI culture is.
	/// </summary>
	[Fact]
	public void MessageCulture_WithCurrentSet_ReturnsCurrent()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "ja-JP", logCulture: "de-DE");

		// Act
		CultureInfo culture = LogCulture.MessageCulture;

		// Assert
		Assert.Equal("de-DE", culture.Name);
	}

	/// <summary>
	/// Verifies that <see cref="LogCulture.MessageCulture"/> falls back to <see cref="CultureInfo.CurrentUICulture"/>, not to
	/// <see cref="CultureInfo.CurrentCulture"/>, when no log culture is set.
	/// </summary>
	[Fact]
	public void MessageCulture_WithoutCurrent_ReturnsTheUiCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "fr-FR");

		// Act
		CultureInfo culture = LogCulture.MessageCulture;

		// Assert
		Assert.Equal("fr-FR", culture.Name);
	}

	/// <summary>
	/// Verifies that <see cref="LogCulture.FormatCulture"/> is <see cref="LogCulture.Current"/> when one is set, whatever the
	/// ambient culture is.
	/// </summary>
	[Fact]
	public void FormatCulture_WithCurrentSet_ReturnsCurrent()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "ja-JP", logCulture: "de-DE");

		// Act
		CultureInfo culture = LogCulture.FormatCulture;

		// Assert
		Assert.Equal("de-DE", culture.Name);
	}

	/// <summary>
	/// Verifies that <see cref="LogCulture.FormatCulture"/> falls back to <see cref="CultureInfo.CurrentCulture"/>, not to
	/// <see cref="CultureInfo.CurrentUICulture"/>, when no log culture is set.
	/// </summary>
	[Fact]
	public void FormatCulture_WithoutCurrent_ReturnsTheCurrentCulture()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "fr-FR");

		// Act
		CultureInfo culture = LogCulture.FormatCulture;

		// Assert
		Assert.Equal("en-US", culture.Name);
	}

	/// <summary>
	/// Verifies that clearing <see cref="LogCulture.Current"/> returns both derived cultures to the ambient ones.
	/// </summary>
	[Fact]
	public void DerivedCultures_AfterClearingCurrent_FollowTheAmbientCultures()
	{
		// Arrange
		using CultureScope scope = new(culture: "en-US", uiCulture: "fr-FR", logCulture: "de-DE");

		// Act
		LogCulture.Current = null;

		// Assert
		Assert.Equal("fr-FR", LogCulture.MessageCulture.Name);
		Assert.Equal("en-US", LogCulture.FormatCulture.Name);
	}

	#endregion

	#region AppContext seeding

	/// <summary>
	/// Verifies that a valid culture name stored in the AppContext switch is turned into that culture.
	/// </summary>
	/// <param name="name">The culture name stored in the switch.</param>
	/// <param name="expected">The expected culture name.</param>
	[Theory]
	[InlineData("de-DE", "de-DE")] // Language and region
	[InlineData("en", "en")] // Neutral culture
	[InlineData("ja-JP", "ja-JP")] // Non-Latin script culture
	[InlineData("  fr-FR  ", "fr-FR")] // Surrounding spaces are trimmed
	[InlineData("\tde-AT\r\n", "de-AT")] // Surrounding control whitespace is trimmed
	public void ReadAppContextCulture_WithAValidName_ReturnsThatCulture(string name, string expected)
	{
		// Act
		CultureInfo? culture = ReadWithSwitch(name);

		// Assert
		Assert.NotNull(culture);
		Assert.Equal(expected, culture.Name);
	}

	/// <summary>
	/// Verifies that a <see cref="CultureInfo"/> instance stored in the AppContext switch is returned as it is.
	/// </summary>
	[Fact]
	public void ReadAppContextCulture_WithACultureInfoInstance_ReturnsThatInstance()
	{
		// Arrange
		CultureInfo instance = CultureInfo.GetCultureInfo("fr-CA");

		// Act
		CultureInfo? culture = ReadWithSwitch(instance);

		// Assert
		Assert.Same(instance, culture);
	}

	/// <summary>
	/// Verifies that a name that cannot be a culture name on any platform is ignored instead of throwing, so logging never fails
	/// type initialization.
	/// </summary>
	/// <param name="name">The unusable culture name.</param>
	[Theory]
	[InlineData("!!!")] // Not a culture name at all
	[InlineData("not a culture!")] // Spaces and punctuation
	[InlineData("@@")] // Only separators
	[InlineData("verylonglanguagesubtag")] // A language subtag longer than eight letters
	public void ReadAppContextCulture_WithAnInvalidName_ReturnsNullWithoutThrowing(string name)
	{
		// Act
		CultureInfo? culture = null;
		Exception? thrown = Record.Exception(() =>
		{
			culture = ReadWithSwitch(name);
		});

		// Assert
		Assert.Null(thrown);
		Assert.Null(culture);
	}

	/// <summary>
	/// Verifies that a well-formed name no predefined culture has never throws either. Whether it yields a culture depends on the
	/// platform: ICU on Linux and macOS creates a custom culture for it, Windows rejects it, so only the absence of an exception is asserted.
	/// </summary>
	/// <param name="name">The well-formed but unknown culture name.</param>
	[Theory]
	[InlineData("not-a-culture")] // Well formed, no such culture
	[InlineData("de_DE")] // Underscore instead of a hyphen
	public void ReadAppContextCulture_WithAWellFormedUnknownName_DoesNotThrow(string name)
	{
		// Act
		Exception? thrown = Record.Exception(() => ReadWithSwitch(name));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that an empty or white-space name is treated as not configured.
	/// </summary>
	/// <param name="name">The empty or white-space value.</param>
	[Theory]
	[InlineData("")] // Empty
	[InlineData("   ")] // Spaces only
	[InlineData("\t\r\n")] // Control whitespace only
	public void ReadAppContextCulture_WithAnEmptyOrWhiteSpaceName_ReturnsNull(string name)
	{
		// Act
		CultureInfo? culture = ReadWithSwitch(name);

		// Assert
		Assert.Null(culture);
	}

	/// <summary>
	/// Verifies that an absent switch means no log culture.
	/// </summary>
	[Fact]
	public void ReadAppContextCulture_WithNoSwitch_ReturnsNull()
	{
		// Act
		CultureInfo? culture = ReadWithSwitch(null);

		// Assert
		Assert.Null(culture);
	}

	/// <summary>
	/// Verifies that a value that is neither a string nor a culture is ignored.
	/// </summary>
	[Fact]
	public void ReadAppContextCulture_WithAnIntegerValue_ReturnsNull()
	{
		// Act
		CultureInfo? culture = ReadWithSwitch(1031);

		// Assert
		Assert.Null(culture);
	}

	/// <summary>
	/// Verifies that an arbitrary object stored in the switch is ignored.
	/// </summary>
	[Fact]
	public void ReadAppContextCulture_WithAnArbitraryObject_ReturnsNull()
	{
		// Act
		CultureInfo? culture = ReadWithSwitch(new object());

		// Assert
		Assert.Null(culture);
	}

	/// <summary>
	/// Verifies that the test helper itself leaves the AppContext switch and <see cref="LogCulture.Current"/> as it found them.
	/// </summary>
	[Fact]
	public void ReadAppContextCulture_AfterARead_LeavesTheProcessStateUnchanged()
	{
		// Arrange
		using CultureScope scope = new(logCulture: "it-IT");
		object? switchBefore = AppContext.GetData(LogCulture.APP_CONTEXT_SWITCH);

		// Act
		CultureInfo? culture = ReadWithSwitch("de-DE");

		// Assert
		Assert.Equal("de-DE", culture?.Name);
		Assert.Equal("it-IT", LogCulture.Current?.Name);
		Assert.Equal(switchBefore, AppContext.GetData(LogCulture.APP_CONTEXT_SWITCH));
	}

	#endregion

	#region Concurrency

	/// <summary>
	/// Verifies that concurrent writers and readers never throw and never observe a value nobody wrote.
	/// </summary>
	[Fact]
	public void CurrentAndDerivedCultures_UnderConcurrentReadsAndWrites_AlwaysReturnAWrittenValue()
	{
		// Arrange
		using CultureScope scope = new();
		const int ITERATIONS = 10_000;
		CultureInfo first = CultureInfo.GetCultureInfo("de-DE");
		CultureInfo second = CultureInfo.GetCultureInfo("fr-FR");
		ConcurrentBag<string> unexpected = [];
		LogCulture.Current = first;

		// Act
		ParallelLoopResult result = default;
		Exception? thrown = Record.Exception(() =>
		{
			result = Parallel.For(0, ITERATIONS, iteration =>
			{
				LogCulture.Current = iteration % 2 == 0 ? first : second;

				CultureInfo? current = LogCulture.Current;
				CultureInfo message = LogCulture.MessageCulture;
				CultureInfo format = LogCulture.FormatCulture;

				if (current != first && current != second)
				{
					unexpected.Add($"Current: {current?.Name}");
				}

				if (message != first && message != second)
				{
					unexpected.Add($"MessageCulture: {message.Name}");
				}

				if (format != first && format != second)
				{
					unexpected.Add($"FormatCulture: {format.Name}");
				}
			});
		});

		// Assert
		Assert.Null(thrown);
		Assert.True(result.IsCompleted);
		Assert.Empty(unexpected);
	}

	#endregion
}
