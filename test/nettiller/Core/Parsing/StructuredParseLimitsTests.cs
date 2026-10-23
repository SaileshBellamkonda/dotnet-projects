// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="StructuredParseLimits"/>: the defaults and the validation of the bounds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredParseLimitsTests
{
	[Fact]
	public void Defaults_AreTheSizeOfTheSessionOutputAndOneMinute()
	{
		// Arrange & Act
		StructuredParseLimits limits = new();

		// Assert
		Assert.Equal(NetTillerOptions.DEFAULT_MAX_BUFFERED_OUTPUT_LENGTH, limits.MaxInputLength);
		Assert.Equal(TimeSpan.FromMinutes(1), limits.Timeout);
	}

	[Fact]
	public void Init_PositiveBoundsAndInfiniteTimeout_AreKept()
	{
		// Arrange & Act
		StructuredParseLimits limits = new() { MaxInputLength = 10, Timeout = Timeout.InfiniteTimeSpan };

		// Assert
		Assert.Equal(10, limits.MaxInputLength);
		Assert.Equal(Timeout.InfiniteTimeSpan, limits.Timeout);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Init_NonPositiveLength_Throws(int length)
	{
		// Arrange & Act
		ArgumentOutOfRangeException ex = Assert.Throws<ArgumentOutOfRangeException>(() => new StructuredParseLimits { MaxInputLength = length });

		// Assert
		Assert.Equal("value", ex.ParamName);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	public void Init_NonPositiveTimeout_Throws(int milliseconds)
	{
		// Arrange & Act
		ArgumentOutOfRangeException ex = Assert.Throws<ArgumentOutOfRangeException>(() => new StructuredParseLimits { Timeout = TimeSpan.FromMilliseconds(milliseconds) });

		// Assert
		Assert.Equal("value", ex.ParamName);
	}
}
