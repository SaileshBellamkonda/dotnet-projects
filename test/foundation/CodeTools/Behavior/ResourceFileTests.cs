// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Resources;

namespace GoldBull.CodeTools.Behavior;

/// <summary>
/// Tests of the resource files of this project as the build handles them: they stay embedded resources, so the SDK builds their
/// satellite assemblies, and the generator reads the same files without saying anything about the ones that are not log messages.
/// </summary>
/// <remarks>
/// The generator bakes the texts it needs into the code, so nothing at run time reads these resources. The embedding is pinned
/// because the files are shared with code that does use <see cref="ResourceManager"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ResourceFileTests
{
	private const string BEHAVIOR_FOLDER = "test/foundation/CodeTools/Behavior/";

	private static readonly string[] _neutralAndTranslationFiles =
	[
		"Neutral/Texts.resx",
		"Neutral/Texts.de.resx",
		"Other/Whatever.fr-FR.resx",
	];

	private static readonly string[] _uiFiles =
	[
		"Ui/Labels.resx",
		"Ui/Labels.de.resx",
		"Ui/More.de.resx",
	];

	#region Embedded resources

	/// <summary>
	/// The resource files with a culture become satellite assemblies next to the test assembly.
	/// </summary>
	[Theory]
	[InlineData("de")]
	[InlineData("de-AT")]
	[InlineData("fr-FR")]
	public void SatelliteAssembly_ForACultureWithAResxFile_ExistsNextToTheTestAssembly(string culture)
	{
		// Arrange
		string path = Path.Combine(AppContext.BaseDirectory, culture, "GoldBull.CodeTools.Tests.resources.dll");

		// Act
		bool exists = File.Exists(path);

		// Assert
		Assert.True(exists, path);
	}

	/// <summary>
	/// A culture no resource file has gets no satellite assembly.
	/// </summary>
	[Fact]
	public void SatelliteAssembly_ForACultureWithoutAResxFile_DoesNotExist()
	{
		// Arrange
		string path = Path.Combine(AppContext.BaseDirectory, "ja-JP", "GoldBull.CodeTools.Tests.resources.dll");

		// Act
		bool exists = File.Exists(path);

		// Assert
		Assert.False(exists, path);
	}

	/// <summary>
	/// The resource file without a culture is embedded in the test assembly, under the name the folder and file give it.
	/// </summary>
	[Theory]
	[InlineData("Neutral.Texts.resources")]
	[InlineData("Ui.Labels.resources")]
	public void NeutralResxFile_IsEmbeddedInTheTestAssembly(string suffix)
	{
		// Arrange
		string[] names = typeof(ResourceFileTests).Assembly.GetManifestResourceNames();

		// Act
		bool embedded = names.Any(name => name.EndsWith("." + suffix, StringComparison.Ordinal));

		// Assert
		Assert.True(embedded, string.Join(", ", names));
	}

	/// <summary>
	/// The satellite assembly holds the translation of the file, so a <see cref="ResourceManager"/> finds the same text the
	/// generator baked in.
	/// </summary>
	[Fact]
	public void ResourceManager_ReadsTheGermanTextFromTheSatelliteAssembly()
	{
		// Arrange
		string manifestName = typeof(ResourceFileTests).Assembly.GetManifestResourceNames().Single(name => name.EndsWith(".Neutral.Texts.resources", StringComparison.Ordinal));
		ResourceManager manager = new(manifestName[..^".resources".Length], typeof(ResourceFileTests).Assembly);

		// Act
		string? neutral = manager.GetString("ResxNeutralLog.OrderShipped", CultureInfo.InvariantCulture);
		string? german = manager.GetString("ResxNeutralLog.OrderShipped", CultureInfo.GetCultureInfo("de"));

		// Assert
		Assert.Equal("Order {OrderId} was shipped by {Carrier}.", neutral);
		Assert.Equal("Bestellung {OrderId} wurde von {Carrier} versendet.", german);
	}

	#endregion

	#region What the generator says about the files

	/// <summary>
	/// The neutral file, its translations and the log type compile together without a word from the generator.
	/// </summary>
	[Fact]
	public void LogResourceFiles_AreReadWithoutAnyDiagnostic()
	{
		// Arrange
		string source = LogSource.USINGS + "\n" + RepositoryFiles.ReadAllText(BEHAVIOR_FOLDER + "ResxNeutralLog.cs");
		List<(string Path, string Text)> files = [.. _neutralAndTranslationFiles.Concat(_uiFiles).Select(name => ("/repo/" + name, RepositoryFiles.ReadAllText(BEHAVIOR_FOLDER + name)))];

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/repo/ResxNeutralLog.cs", source)], files);

		// Assert
		RunAssert.Clean(run);
		string generated = RunAssert.OnlySource(run);
		Assert.Contains("__LocalizedLogCultures = new string[] { \"de\", \"fr-FR\" }", generated, StringComparison.Ordinal);
	}

	/// <summary>
	/// Resource files for screens, with keys that are not the key of any method and one key twice in two files of one culture,
	/// are left alone: not read for log messages, so not reported either.
	/// </summary>
	[Fact]
	public void UiResourceFiles_AreIgnoredWithoutAnyDiagnostic()
	{
		// Arrange
		List<(string Path, string Text)> files = [.. _uiFiles.Select(name => ("/repo/" + name, RepositoryFiles.ReadAllText(BEHAVIOR_FOLDER + name)))];
		string source = LogSource.StaticClass("""
			[LocalizedLoggerMessage(LogLevel.Information, "Saved {Count} orders.")]
			public static partial void Saved(ILogger logger, int count);
			""");

		// Act
		GeneratorRun run = GeneratorHarness.RunFiles([("/repo/Log.cs", source)], files);

		// Assert
		RunAssert.Clean(run);
		Assert.DoesNotContain("__LocalizedLogCultures", RunAssert.OnlySource(run), StringComparison.Ordinal);
	}

	/// <summary>
	/// The UI files really are the shape the test above claims: the same key twice in two files of one culture.
	/// </summary>
	[Fact]
	public void UiResourceFiles_HoldTheSameKeyInTwoFilesOfOneCulture()
	{
		// Arrange
		string labels = RepositoryFiles.ReadAllText(BEHAVIOR_FOLDER + "Ui/Labels.de.resx");
		string more = RepositoryFiles.ReadAllText(BEHAVIOR_FOLDER + "Ui/More.de.resx");

		// Act & Assert
		Assert.Contains("name=\"Button.Save\"", labels, StringComparison.Ordinal);
		Assert.Contains("name=\"Button.Save\"", more, StringComparison.Ordinal);
	}

	#endregion
}
