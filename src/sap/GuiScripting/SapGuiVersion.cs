// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Identifies an SAP GUI for Windows release by its major and minor number.
/// </summary>
/// <param name="Major">The major release number, for example <c>8</c>.</param>
/// <param name="Minor">The minor release number, for example <c>0</c> for release 8.00 or <c>10</c> for release 8.10.</param>
/// <remarks>
/// <para>
/// Instances compare by <see cref="Major"/> and then <see cref="Minor"/>. The patch level, revision, and build number of an installation are not part of the value:
/// validated behavior is tied to the release, not to a patch.
/// </para>
/// <para>
/// <see cref="ToString"/> formats the minor number with two digits, matching how SAP names releases (<c>8.00</c>, <c>8.10</c>).
/// </para>
/// </remarks>
/// <seealso cref="SapGuiVersionRange"/>
public readonly record struct SapGuiVersion(int Major, int Minor) : IComparable<SapGuiVersion>
{
	/// <summary>
	/// Determines whether one version is lower than another.
	/// </summary>
	/// <param name="left">The first version.</param>
	/// <param name="right">The second version.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> precedes <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
	public static bool operator <(SapGuiVersion left, SapGuiVersion right) => left.CompareTo(right) < 0;

	/// <summary>
	/// Determines whether one version is lower than or equal to another.
	/// </summary>
	/// <param name="left">The first version.</param>
	/// <param name="right">The second version.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> precedes or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
	public static bool operator <=(SapGuiVersion left, SapGuiVersion right) => left.CompareTo(right) <= 0;

	/// <summary>
	/// Determines whether one version is higher than another.
	/// </summary>
	/// <param name="left">The first version.</param>
	/// <param name="right">The second version.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> follows <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
	public static bool operator >(SapGuiVersion left, SapGuiVersion right) => left.CompareTo(right) > 0;

	/// <summary>
	/// Determines whether one version is higher than or equal to another.
	/// </summary>
	/// <param name="left">The first version.</param>
	/// <param name="right">The second version.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> follows or equals <paramref name="right"/>; otherwise, <see langword="false"/>.</returns>
	public static bool operator >=(SapGuiVersion left, SapGuiVersion right) => left.CompareTo(right) >= 0;

	/// <summary>
	/// Compares this version with another one.
	/// </summary>
	/// <param name="other">The version to compare with.</param>
	/// <returns>A negative number when this version is lower, zero when equal, and a positive number when higher than <paramref name="other"/>.</returns>
	public int CompareTo(SapGuiVersion other)
	{
		int major = Major.CompareTo(other.Major);
		return major != 0 ? major : Minor.CompareTo(other.Minor);
	}

	/// <summary>
	/// Formats the version as <c>Major.MM</c>.
	/// </summary>
	/// <returns>The formatted version, for example <c>8.00</c> or <c>8.10</c>.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor:00}");
}
