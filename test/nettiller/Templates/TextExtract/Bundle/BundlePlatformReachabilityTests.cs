// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Tests of the platform file of the shared bundle and of the bundle itself: the platform file lists exactly the template platforms of the default driver registry that no vendor folder serves, every one of them marked as having no
/// templates, and the engine assembly embeds no catalog and no template, since the templates of the vendors live in the packs of their packages. The catalogs and the templates of the vendor folders are checked in the tests of the
/// vendor folders (<c>VendorReachabilityTests</c>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundlePlatformReachabilityTests
{
	private const int MAX_LISTED = 12;

	private static string Listed(IEnumerable<string> names)
	{
		string[] all = [.. names];
		return string.Join(", ", all.Take(MAX_LISTED)) + (all.Length > MAX_LISTED ? ", ... (" + all.Length.ToString(CultureInfo.InvariantCulture) + " in all)" : string.Empty);
	}

	/// <summary>
	/// The platform file lists, once each, exactly the template platforms that the device types of the default registry can ask for (the own platform and the fallbacks of every device type), except those of the drivers whose defining
	/// assembly has a folder of vendor templates: a vendor whose templates have moved lists its platforms in its own platform file, and the aggregate tests of the umbrella package prove that the platform files of all vendors together
	/// equal the platforms of the default registry. The rule is <see cref="SharedPlatformExpectation"/>.
	/// </summary>
	[Fact]
	public void PlatformFile_Names_AreTheTemplatePlatformsOfTheDefaultDriversWhoseAssemblyHasNoTemplatesFolder()
	{
		// Arrange
		string[] expected = SharedPlatformExpectation.OfRegistry(AllDrivers.Registry, SharedPlatformExpectation.VendorAssembliesWithTemplates(SharedPlatformExpectation.FindRepositoryRoot()));

		// Act
		string[] listed = [.. BundlePlatformFile.Read().Select(static platform => platform.Name)];
		string[] missing = [.. expected.Except(listed, StringComparer.Ordinal)];
		string[] surplus = [.. listed.Except(expected, StringComparer.Ordinal)];
		string[] repeated = [.. listed.GroupBy(static name => name, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(static group => group.Key)];

		// Assert
		Assert.True(missing.Length == 0, "Template platforms that a driver of the default registry without a vendor templates folder can ask for but " + BundlePlatformFile.FILE_NAME + " does not list: " + Listed(missing));
		Assert.True(surplus.Length == 0, "Platforms listed in " + BundlePlatformFile.FILE_NAME + " that no driver of the default registry without a vendor templates folder asks for: " + Listed(surplus));
		Assert.True(repeated.Length == 0, "Platforms listed more than once in " + BundlePlatformFile.FILE_NAME + ": " + Listed(repeated));
		Assert.Equal(expected, listed.Order(StringComparer.Ordinal).ToArray());
	}

	/// <summary>Every platform that the platform file lists is marked <c>no-templates</c>: the engine holds no template, and a platform that has templates is listed in the platform file of the templates folder of its vendor.</summary>
	[Fact]
	public void PlatformFile_Names_AreAllMarkedNoTemplates()
	{
		// Arrange
		IReadOnlyList<ListedPlatform> platforms = BundlePlatformFile.Read();

		// Act
		string[] unmarked = [.. platforms.Where(static platform => !platform.NoTemplates).Select(static platform => platform.Name)];

		// Assert
		Assert.NotEmpty(platforms);
		Assert.True(unmarked.Length == 0, "Platforms listed in " + BundlePlatformFile.FILE_NAME + " without the marker " + BundlePlatformFile.NO_TEMPLATES_MARKER + ": " + Listed(unmarked));
	}

	/// <summary>The engine assembly embeds no catalog, no template and no licence file of a collection: every collection of templates ships in the pack of a vendor package.</summary>
	[Fact]
	public void Assembly_OfTheEngine_EmbedsNoCatalogAndNoTemplate()
	{
		// Act
		string[] embedded =
		[
			.. typeof(TextExtractTemplateOptions).Assembly.GetManifestResourceNames()
				.Where(static name => name.StartsWith("textextract/", StringComparison.Ordinal)
					|| name.EndsWith(TemplateFileNames.TEMPLATE_EXTENSION, StringComparison.Ordinal)
					|| name.EndsWith(TemplateFileNames.CATALOG, StringComparison.Ordinal)
					|| name.EndsWith("LICENSE", StringComparison.Ordinal))
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.True(embedded.Length == 0, "Resources of the engine assembly that belong to a collection of templates: " + Listed(embedded));
	}
}
