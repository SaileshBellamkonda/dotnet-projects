// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Tests of <see cref="SapGuiVersion"/>: ordering, equality and formatting.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiVersionTests
{
	/// <summary>
	/// Verifies that versions order by major and then minor number.
	/// </summary>
	/// <param name="leftMajor">The major number of the lower version.</param>
	/// <param name="leftMinor">The minor number of the lower version.</param>
	/// <param name="rightMajor">The major number of the higher version.</param>
	/// <param name="rightMinor">The minor number of the higher version.</param>
	[Theory]
	[InlineData(8, 0, 8, 10)]
	[InlineData(7, 70, 8, 0)]
	[InlineData(8, 10, 9, 0)]
	[InlineData(8, 9, 8, 10)]
	public void CompareTo_OrdersByMajorThenMinor(int leftMajor, int leftMinor, int rightMajor, int rightMinor)
	{
		// Arrange
		SapGuiVersion lower = new(leftMajor, leftMinor);
		SapGuiVersion higher = new(rightMajor, rightMinor);

		// Act & Assert
		Assert.True(lower.CompareTo(higher) < 0);
		Assert.True(higher.CompareTo(lower) > 0);
		Assert.True(lower < higher);
		Assert.True(lower <= higher);
		Assert.True(higher > lower);
		Assert.True(higher >= lower);
		Assert.False(higher < lower);
		Assert.False(lower > higher);
	}

	/// <summary>
	/// Verifies that equal versions compare as equal in every operator.
	/// </summary>
	[Fact]
	public void CompareTo_EqualVersions_AreEqual()
	{
		// Arrange
		SapGuiVersion first = new(8, 10);
		SapGuiVersion second = new(8, 10);

		// Act & Assert
		Assert.Equal(0, first.CompareTo(second));
		Assert.True(first <= second);
		Assert.True(first >= second);
		Assert.False(first < second);
		Assert.False(first > second);
		Assert.Equal(first, second);
	}

	/// <summary>
	/// Verifies that the minor number is formatted with two digits.
	/// </summary>
	/// <param name="major">The major number.</param>
	/// <param name="minor">The minor number.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(8, 0, "8.00")]
	[InlineData(8, 10, "8.10")]
	[InlineData(7, 70, "7.70")]
	[InlineData(8, 5, "8.05")]
	public void ToString_FormatsMinorWithTwoDigits(int major, int minor, string expected)
	{
		// Arrange
		SapGuiVersion version = new(major, minor);

		// Act
		string text = version.ToString();

		// Assert
		Assert.Equal(expected, text);
	}
}
