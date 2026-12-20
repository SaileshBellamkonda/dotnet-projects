// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Describes an inclusive range of SAP GUI releases.
/// </summary>
/// <param name="Minimum">The lowest release in the range.</param>
/// <param name="Maximum">The highest release in the range.</param>
/// <remarks>
/// <para>
/// Both bounds are part of the range. The connector uses a range to decide which attached SAP GUI releases it is validated against; see
/// <see cref="SapGuiScriptingOptions.SupportedVersions"/>.
/// </para>
/// </remarks>
/// <seealso cref="SapGuiVersion"/>
public readonly record struct SapGuiVersionRange(SapGuiVersion Minimum, SapGuiVersion Maximum)
{
	/// <summary>
	/// Determines whether a release lies within the range.
	/// </summary>
	/// <param name="version">The release to test.</param>
	/// <returns><see langword="true"/> when <paramref name="version"/> is at least <see cref="Minimum"/> and at most <see cref="Maximum"/>; otherwise, <see langword="false"/>.</returns>
	public bool Contains(SapGuiVersion version) => version >= Minimum && version <= Maximum;

	/// <summary>
	/// Formats the range as <c>Minimum-Maximum</c>.
	/// </summary>
	/// <returns>The formatted range, for example <c>8.00-8.10</c>.</returns>
	public override string ToString() => $"{Minimum}-{Maximum}";
}
