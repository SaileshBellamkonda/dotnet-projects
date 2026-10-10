// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Unit tests for <see cref="LogEventRange"/>: construction, containment, overlap and record equality.
/// </summary>
/// <remarks>
/// <para>
/// Test categories:
/// <list type="bullet">
///   <item>Constructor validation</item>
///   <item>Containment at the boundaries</item>
///   <item>Overlap: touching, adjacent, nested, disjoint and symmetric</item>
///   <item>Record value equality and derived records</item>
/// </list>
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LogEventRangeTests
{
	#region Constructor

	/// <summary>
	/// Verifies that the constructor stores the area and both bounds.
	/// </summary>
	[Fact]
	public void Constructor_WithValidArguments_StoresTheValues()
	{
		// Act
		LogEventRange range = new("Connections", 1000, 1099);

		// Assert
		Assert.Equal("Connections", range.Area);
		Assert.Equal(1000, range.First);
		Assert.Equal(1099, range.Last);
	}

	/// <summary>
	/// Verifies that a block of a single id, where the last id equals the first, is accepted.
	/// </summary>
	[Fact]
	public void Constructor_WithLastEqualToFirst_IsAccepted()
	{
		// Act
		LogEventRange range = new("Single", 7, 7);

		// Assert
		Assert.Equal(7, range.First);
		Assert.Equal(7, range.Last);
	}

	/// <summary>
	/// Verifies that a null area throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void Constructor_WithANullArea_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new LogEventRange(null!, 1, 2));

		// Assert
		Assert.Equal("area", exception.ParamName);
	}

	/// <summary>
	/// Verifies that an empty or white-space area throws <see cref="ArgumentException"/>.
	/// </summary>
	/// <param name="area">The blank area name.</param>
	[Theory]
	[InlineData("")] // Empty
	[InlineData(" ")] // One space
	[InlineData("   ")] // Several spaces
	[InlineData("\t\r\n")] // Control whitespace
	public void Constructor_WithABlankArea_ThrowsArgumentException(string area)
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new LogEventRange(area, 1, 2));

		// Assert
		Assert.Equal("area", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a first id that is zero or negative throws <see cref="ArgumentOutOfRangeException"/>.
	/// </summary>
	/// <param name="first">The non-positive first id.</param>
	[Theory]
	[InlineData(0)] // Zero
	[InlineData(-1)] // Minus one, the "no id" marker
	[InlineData(int.MinValue)] // Smallest integer
	public void Constructor_WithAFirstIdThatIsNotPositive_ThrowsArgumentOutOfRangeException(int first)
	{
		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new LogEventRange("Area", first, 10));

		// Assert
		Assert.Equal("first", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a last id below the first id throws <see cref="ArgumentOutOfRangeException"/>.
	/// </summary>
	/// <param name="first">The first id.</param>
	/// <param name="last">The last id, below the first.</param>
	[Theory]
	[InlineData(10, 9)] // One below
	[InlineData(1000, 1)] // Far below
	[InlineData(5, -5)] // Negative
	public void Constructor_WithALastIdBelowTheFirst_ThrowsArgumentOutOfRangeException(int first, int last)
	{
		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => new LogEventRange("Area", first, last));

		// Assert
		Assert.Equal("last", exception.ParamName);
	}

	#endregion

	#region Contains

	/// <summary>
	/// Verifies that both bounds and every id between them are contained.
	/// </summary>
	/// <param name="eventId">The id to test.</param>
	[Theory]
	[InlineData(10)] // First, inclusive
	[InlineData(11)] // Just above the first
	[InlineData(15)] // Middle
	[InlineData(19)] // Just below the last
	[InlineData(20)] // Last, inclusive
	public void Contains_WithAnIdInsideTheBlock_ReturnsTrue(int eventId)
	{
		// Arrange
		LogEventRange range = new("Area", 10, 20);

		// Act
		bool contained = range.Contains(eventId);

		// Assert
		Assert.True(contained);
	}

	/// <summary>
	/// Verifies that ids just outside either bound, and far outside, are not contained.
	/// </summary>
	/// <param name="eventId">The id to test.</param>
	[Theory]
	[InlineData(9)] // Just below the first
	[InlineData(21)] // Just above the last
	[InlineData(0)] // Zero
	[InlineData(-1)] // The "no id" marker
	[InlineData(int.MaxValue)] // Far above
	public void Contains_WithAnIdOutsideTheBlock_ReturnsFalse(int eventId)
	{
		// Arrange
		LogEventRange range = new("Area", 10, 20);

		// Act
		bool contained = range.Contains(eventId);

		// Assert
		Assert.False(contained);
	}

	/// <summary>
	/// Verifies that a block of one id contains exactly that id.
	/// </summary>
	[Fact]
	public void Contains_OnASingleIdBlock_ContainsOnlyThatId()
	{
		// Arrange
		LogEventRange range = new("Single", 7, 7);

		// Act & Assert
		Assert.True(range.Contains(7));
		Assert.False(range.Contains(6));
		Assert.False(range.Contains(8));
	}

	#endregion

	#region Overlaps

	/// <summary>
	/// Verifies that two blocks sharing exactly one id, the last of one and the first of the other, overlap.
	/// </summary>
	[Fact]
	public void Overlaps_WithTouchingBlocks_ReturnsTrue()
	{
		// Arrange
		LogEventRange left = new("Left", 1, 5);
		LogEventRange right = new("Right", 5, 10);

		// Act
		bool overlaps = left.Overlaps(right);

		// Assert
		Assert.True(overlaps);
	}

	/// <summary>
	/// Verifies that blocks with no shared id, even when one starts right after the other ends, do not overlap.
	/// </summary>
	[Fact]
	public void Overlaps_WithAdjacentBlocks_ReturnsFalse()
	{
		// Arrange
		LogEventRange left = new("Left", 1, 5);
		LogEventRange right = new("Right", 6, 10);

		// Act
		bool overlaps = left.Overlaps(right);

		// Assert
		Assert.False(overlaps);
	}

	/// <summary>
	/// Verifies that a block inside another overlaps it, whichever one is asked.
	/// </summary>
	[Fact]
	public void Overlaps_WithANestedBlock_ReturnsTrueBothWays()
	{
		// Arrange
		LogEventRange outer = new("Outer", 1, 100);
		LogEventRange inner = new("Inner", 40, 60);

		// Act & Assert
		Assert.True(outer.Overlaps(inner));
		Assert.True(inner.Overlaps(outer));
	}

	/// <summary>
	/// Verifies that blocks far apart do not overlap, whichever one is asked.
	/// </summary>
	[Fact]
	public void Overlaps_WithDisjointBlocks_ReturnsFalseBothWays()
	{
		// Arrange
		LogEventRange low = new("Low", 1, 10);
		LogEventRange high = new("High", 100, 110);

		// Act & Assert
		Assert.False(low.Overlaps(high));
		Assert.False(high.Overlaps(low));
	}

	/// <summary>
	/// Verifies that blocks that partly cover each other overlap, whichever one is asked.
	/// </summary>
	[Fact]
	public void Overlaps_WithPartiallyCoveringBlocks_IsSymmetric()
	{
		// Arrange
		LogEventRange left = new("Left", 1, 10);
		LogEventRange right = new("Right", 8, 20);

		// Act & Assert
		Assert.True(left.Overlaps(right));
		Assert.True(right.Overlaps(left));
	}

	/// <summary>
	/// Verifies that a block overlaps itself.
	/// </summary>
	[Fact]
	public void Overlaps_WithItself_ReturnsTrue()
	{
		// Arrange
		LogEventRange range = new("Area", 1, 10);

		// Act
		bool overlaps = range.Overlaps(range);

		// Assert
		Assert.True(overlaps);
	}

	/// <summary>
	/// Verifies that a null block throws <see cref="ArgumentNullException"/>.
	/// </summary>
	[Fact]
	public void Overlaps_WithNull_ThrowsArgumentNullException()
	{
		// Arrange
		LogEventRange range = new("Area", 1, 10);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => range.Overlaps(null!));

		// Assert
		Assert.Equal("other", exception.ParamName);
	}

	#endregion

	#region Record equality

	/// <summary>
	/// Verifies that two blocks with the same values are equal and share a hash code.
	/// </summary>
	[Fact]
	public void Equals_WithTheSameValues_ReturnsTrue()
	{
		// Arrange
		LogEventRange left = new("Area", 1, 10);
		LogEventRange right = new("Area", 1, 10);

		// Assert
		Assert.Equal(left, right);
		Assert.True(left == right);
		Assert.Equal(left.GetHashCode(), right.GetHashCode());
	}

	/// <summary>
	/// Verifies that a difference in any of the three values makes two blocks unequal.
	/// </summary>
	/// <param name="area">The area of the second block.</param>
	/// <param name="first">The first id of the second block.</param>
	/// <param name="last">The last id of the second block.</param>
	[Theory]
	[InlineData("Other", 1, 10)] // Different area
	[InlineData("Area", 2, 10)] // Different first
	[InlineData("Area", 1, 11)] // Different last
	[InlineData("area", 1, 10)] // The area comparison is case sensitive
	public void Equals_WithADifferentValue_ReturnsFalse(string area, int first, int last)
	{
		// Arrange
		LogEventRange left = new("Area", 1, 10);
		LogEventRange right = new(area, first, last);

		// Assert
		Assert.NotEqual(left, right);
		Assert.True(left != right);
	}

	/// <summary>
	/// Verifies that a <see langword="with"/> expression copies the values it does not change.
	/// </summary>
	[Fact]
	public void With_Expression_CopiesTheBlock()
	{
		// Arrange
		LogEventRange original = new("Area", 1, 10);

		// Act
		LogEventRange copy = original with { };

		// Assert
		Assert.Equal(original, copy);
		Assert.NotSame(original, copy);
	}

	#endregion

	#region Derived records

	/// <summary>
	/// Verifies that a derived record carries its own fact and still behaves as a block.
	/// </summary>
	[Fact]
	public void DerivedRecord_ExposesTheBaseValuesAndItsOwnFact()
	{
		// Act
		DerivedLogEventRange range = new("Pools", 1100, 1199, "team-a");

		// Assert
		Assert.Equal("Pools", range.Area);
		Assert.Equal(1100, range.First);
		Assert.Equal(1199, range.Last);
		Assert.Equal("team-a", range.Extra);
		Assert.True(range.Contains(1150));
		Assert.False(range.Contains(1200));
	}

	/// <summary>
	/// Verifies that the base validation applies to a derived record.
	/// </summary>
	[Fact]
	public void DerivedRecord_WithABlankArea_ThrowsArgumentException()
	{
		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new DerivedLogEventRange(" ", 1, 2, "x"));

		// Assert
		Assert.Equal("area", exception.ParamName);
	}

	/// <summary>
	/// Verifies that equality of a derived record includes the extra member.
	/// </summary>
	[Fact]
	public void DerivedRecord_Equality_IncludesTheExtraMember()
	{
		// Arrange
		DerivedLogEventRange left = new("Pools", 1100, 1199, "team-a");
		DerivedLogEventRange same = new("Pools", 1100, 1199, "team-a");
		DerivedLogEventRange other = new("Pools", 1100, 1199, "team-b");

		// Assert
		Assert.Equal(left, same);
		Assert.Equal(left.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(left, other);
	}

	/// <summary>
	/// Verifies that a derived record and a base record with the same three values are not equal, because the record type is part
	/// of equality.
	/// </summary>
	[Fact]
	public void DerivedRecord_ComparedWithABaseRecord_IsNotEqual()
	{
		// Arrange
		LogEventRange baseRange = new("Pools", 1100, 1199);
		LogEventRange derived = new DerivedLogEventRange("Pools", 1100, 1199, "team-a");

		// Assert
		Assert.NotEqual(baseRange, derived);
		Assert.NotEqual(derived, baseRange);
	}

	/// <summary>
	/// Verifies that a derived record overlaps a base record by its inherited bounds.
	/// </summary>
	[Fact]
	public void DerivedRecord_Overlaps_UsesTheInheritedBounds()
	{
		// Arrange
		DerivedLogEventRange derived = new("Pools", 1100, 1199, "team-a");
		LogEventRange baseRange = new("Connections", 1000, 1100);

		// Act & Assert
		Assert.True(derived.Overlaps(baseRange));
		Assert.True(baseRange.Overlaps(derived));
	}

	#endregion
}
