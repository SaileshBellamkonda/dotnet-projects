// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Tests of <see cref="SapGuiVersionRange"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiVersionRangeTests
{
	private static readonly SapGuiVersionRange _range = new(new SapGuiVersion(8, 0), new SapGuiVersion(8, 10));

	/// <summary>
	/// Verifies that both bounds and the releases between them are inside the range.
	/// </summary>
	/// <param name="major">The major number.</param>
	/// <param name="minor">The minor number.</param>
	[Theory]
	[InlineData(8, 0)]
	[InlineData(8, 5)]
	[InlineData(8, 10)]
	public void Contains_VersionWithinBounds_ReturnsTrue(int major, int minor)
	{
		// Act
		bool contains = _range.Contains(new SapGuiVersion(major, minor));

		// Assert
		Assert.True(contains);
	}

	/// <summary>
	/// Verifies that a release below the minimum or above the maximum is outside the range.
	/// </summary>
	/// <param name="major">The major number.</param>
	/// <param name="minor">The minor number.</param>
	[Theory]
	[InlineData(7, 70)]
	[InlineData(7, 99)]
	[InlineData(8, 11)]
	[InlineData(8, 20)]
	[InlineData(9, 0)]
	public void Contains_VersionOutsideBounds_ReturnsFalse(int major, int minor)
	{
		// Act
		bool contains = _range.Contains(new SapGuiVersion(major, minor));

		// Assert
		Assert.False(contains);
	}

	/// <summary>
	/// Verifies that a single-release range contains only that release.
	/// </summary>
	[Fact]
	public void Contains_SingleReleaseRange_ContainsOnlyThatRelease()
	{
		// Arrange
		SapGuiVersionRange single = new(new SapGuiVersion(8, 10), new SapGuiVersion(8, 10));

		// Act & Assert
		Assert.True(single.Contains(new SapGuiVersion(8, 10)));
		Assert.False(single.Contains(new SapGuiVersion(8, 0)));
	}

	/// <summary>
	/// Verifies that an inverted range contains nothing.
	/// </summary>
	[Fact]
	public void Contains_InvertedRange_ContainsNothing()
	{
		// Arrange
		SapGuiVersionRange inverted = new(new SapGuiVersion(8, 10), new SapGuiVersion(8, 0));

		// Act & Assert
		Assert.False(inverted.Contains(new SapGuiVersion(8, 5)));
	}

	/// <summary>
	/// Verifies the <c>Minimum-Maximum</c> text of a range.
	/// </summary>
	[Fact]
	public void ToString_FormatsMinimumAndMaximum() => Assert.Equal("8.00-8.10", _range.ToString());
}
