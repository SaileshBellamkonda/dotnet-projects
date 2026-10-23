// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceOutputLimitExceededException"/>: its place in the exception hierarchy, the limit it carries, and the check of the session that raises it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOutputLimitExceededExceptionTests
{
	private const string SECRET_MARKER = "topsecret-marker";

	/// <summary>
	/// Verifies that the exception is a read failure (so handlers of read failures keep working) that is not a timeout (so handlers of timeouts do not
	/// swallow it), and a NetTiller failure.
	/// </summary>
	[Fact]
	public void Type_DerivesFromDeviceReadExceptionButNotFromTheTimeout()
	{
		// Act
		Type type = typeof(DeviceOutputLimitExceededException);

		// Assert
		Assert.True(typeof(DeviceReadException).IsAssignableFrom(type));
		Assert.True(typeof(NetTillerException).IsAssignableFrom(type));
		Assert.False(typeof(DeviceReadTimeoutException).IsAssignableFrom(type));
	}

	/// <summary>
	/// Verifies the standard constructors and that the limit is unknown (zero) unless it is set.
	/// </summary>
	[Fact]
	public void Constructors_WithMessageAndInnerException_KeepThemAndLeaveTheLimitUnset()
	{
		// Arrange
		InvalidOperationException inner = new("inner");

		// Act
		DeviceOutputLimitExceededException empty = new();
		DeviceOutputLimitExceededException withMessage = new("message");
		DeviceOutputLimitExceededException withInner = new("message", inner);
		DeviceOutputLimitExceededException withLimit = new("message") { Limit = 250 };

		// Assert
		Assert.Equal(0, empty.Limit);
		Assert.Equal("message", withMessage.Message);
		Assert.Equal(0, withMessage.Limit);
		Assert.Same(inner, withInner.InnerException);
		Assert.Equal(250, withLimit.Limit);
	}

	/// <summary>
	/// Verifies that the check of the engine raises this exception, carries the limit, and names it in a message that holds none of the output; a length
	/// equal to the limit is within it.
	/// </summary>
	[Fact]
	public void EnsureWithinBufferedOutputLimit_WhenTheLengthExceedsTheLimit_ThrowsWithTheLimitAndWithoutOutput()
	{
		// Act
		Exception? within = Record.Exception(() => DeviceSession.EnsureWithinBufferedOutputLimit(100, 100));
		DeviceOutputLimitExceededException exceeded = Assert.Throws<DeviceOutputLimitExceededException>(() => DeviceSession.EnsureWithinBufferedOutputLimit(101, 100));

		// Assert
		Assert.Null(within);
		Assert.Equal(100, exceeded.Limit);
		Assert.Contains("100", exceeded.Message, StringComparison.Ordinal);
		Assert.Contains("MaxBufferedOutputLength", exceeded.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET_MARKER, exceeded.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the length is compared as a 64-bit number, so a projected size beyond <see cref="int.MaxValue"/> cannot wrap around into the limit.
	/// </summary>
	[Fact]
	public void EnsureWithinBufferedOutputLimit_WithALengthBeyondTheIntegerRange_Throws()
	{
		// Act
		DeviceOutputLimitExceededException exceeded = Assert.Throws<DeviceOutputLimitExceededException>(() => DeviceSession.EnsureWithinBufferedOutputLimit((long)int.MaxValue + 10, int.MaxValue));

		// Assert
		Assert.Equal(int.MaxValue, exceeded.Limit);
	}
}
