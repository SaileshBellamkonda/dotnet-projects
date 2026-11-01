// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// One row of the catalog of a template folder, with the expression that decides which platform names it is reached by.
/// </summary>
/// <remarks>
/// A row is reached by a platform when its platform pattern matches the whole platform name, as the engine matches it (<c>\A(?:pattern)\z</c>, case-sensitive).
/// </remarks>
internal sealed class CatalogRow
{
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(5);

	private readonly Regex _platform;

	/// <summary>Initializes a new instance of the <see cref="CatalogRow"/> class.</summary>
	/// <param name="line">The line of the row in the catalog.</param>
	/// <param name="platformPattern">The platform pattern of the row.</param>
	/// <param name="templateNames">The names of the templates that the row uses.</param>
	internal CatalogRow(int line, string platformPattern, IReadOnlyList<string> templateNames)
	{
		ArgumentNullException.ThrowIfNull(platformPattern);
		ArgumentNullException.ThrowIfNull(templateNames);

		Line = line;
		PlatformPattern = platformPattern;
		TemplateNames = templateNames;

		// The engine wraps a platform pattern the same way and builds it with these options (the match is over the whole platform name).
		_platform = new Regex(@"\A(?:" + platformPattern + @")\z", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, _matchTimeout);
	}

	/// <summary>Gets the line of the row in the catalog.</summary>
	internal int Line { get; }

	/// <summary>Gets the platform pattern of the row.</summary>
	internal string PlatformPattern { get; }

	/// <summary>Gets the names of the templates that the row uses.</summary>
	internal IReadOnlyList<string> TemplateNames { get; }

	/// <summary>Tells whether the row is reached by a platform.</summary>
	/// <param name="platform">The platform name.</param>
	/// <returns><see langword="true"/> when the platform pattern matches the whole name.</returns>
	internal bool Reaches(string platform)
	{
		ArgumentNullException.ThrowIfNull(platform);

		return _platform.IsMatch(platform);
	}
}
