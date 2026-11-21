// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Where the conformance tests find their data: the curated fixtures, which the test project copies next to the test assembly, and the full
/// fixture tree, which the environment variable <c>NTC_TEMPLATES_TESTS_DIR</c> names.
/// </summary>
internal static class ConformanceLocations
{
	/// <summary>The name of the environment variable that names the <c>tests</c> directory of the full fixture tree.</summary>
	internal const string UPSTREAM_VARIABLE = "NTC_TEMPLATES_TESTS_DIR";

	/// <summary>The reason given when a test that needs the full fixture tree is skipped.</summary>
	internal const string UPSTREAM_SKIP_REASON = "The environment variable NTC_TEMPLATES_TESTS_DIR is not set; it names the tests directory of the full fixture tree.";

	/// <summary>Gets the root of the curated fixture tree that the repository keeps, as it lies next to the test assembly.</summary>
	internal static string CuratedFixturesDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tests");

	/// <summary>Gets the root of the full fixture tree, or <see langword="null"/> when the environment variable is not set or blank.</summary>
	internal static string? UpstreamFixturesDirectory
	{
		get
		{
			string? configured = Environment.GetEnvironmentVariable(UPSTREAM_VARIABLE);
			return string.IsNullOrWhiteSpace(configured) ? null : configured;
		}
	}
}
