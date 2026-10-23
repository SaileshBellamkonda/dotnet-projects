// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the exception raised when a read reaches the output limit.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutputLimitTests
{
	/// <summary>
	/// Verifies that the message names the limit and how to raise it, and that the exception carries the limit.
	/// </summary>
	[Fact]
	public void Exceeded_WithALimit_NamesTheLimit()
	{
		// Arrange
		// Act
		DeviceOutputLimitExceededException error = OutputLimit.Exceeded(4096);

		// Assert
		Assert.Equal(4096, error.Limit);
		Assert.Contains("more than 4096 characters", error.Message, StringComparison.Ordinal);
		Assert.Contains("MaxBufferedOutputLength", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a read whose limit is not known to the caller (a flow that only learns that the read was cut off) gets a message that names no number.
	/// </summary>
	[Fact]
	public void Exceeded_WithoutAKnownLimit_NamesNoNumber()
	{
		// Arrange
		// Act
		DeviceOutputLimitExceededException error = OutputLimit.Exceeded(0);

		// Assert
		Assert.DoesNotContain("more than 0", error.Message, StringComparison.Ordinal);
		Assert.Contains("more output than the session may buffer", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a note is appended to the message.
	/// </summary>
	[Fact]
	public void Exceeded_WithANote_AppendsIt()
	{
		// Arrange
		// Act
		DeviceOutputLimitExceededException error = OutputLimit.Exceeded(100, "Three lines had been written.");

		// Assert
		Assert.EndsWith("Three lines had been written.", error.Message, StringComparison.Ordinal);
	}
}
