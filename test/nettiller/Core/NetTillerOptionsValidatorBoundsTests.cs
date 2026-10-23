// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the upper bound that <see cref="NetTillerOptionsValidator"/> puts on <see cref="NetTillerOptions.SessionAcquireTimeout"/>.
/// </summary>
/// <remarks>
/// <para>
/// The per-device gate measures the wait with a <see cref="CancellationTokenSource"/> built from the timeout, and only when the slot is busy. That constructor refuses a wait longer than
/// <c>uint.MaxValue - 1</c> milliseconds with an <see cref="ArgumentOutOfRangeException"/>, so an option far above the bound worked until the device was busy and then failed with a
/// confusing error instead of <see cref="DeviceBusyException"/>. The test of the gate itself went with the gate; the new gate brings its own.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsValidatorBoundsTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	/// <summary>
	/// Verifies that the acquire timeout is accepted up to <c>int.MaxValue</c> milliseconds (the bound of the sibling timeouts) and refused above it, with a message that names the option.
	/// </summary>
	[Fact]
	public void Validate_WithASessionAcquireTimeoutAboveTheBound_Fails()
	{
		// Arrange
		TimeSpan bound = TimeSpan.FromMilliseconds(int.MaxValue);

		// Act
		ValidateOptionsResult atBound = _validator.Validate(null, new NetTillerOptions { SessionAcquireTimeout = bound });
		ValidateOptionsResult aboveBound = _validator.Validate(null, new NetTillerOptions { SessionAcquireTimeout = bound + TimeSpan.FromMilliseconds(1) });
		ValidateOptionsResult huge = _validator.Validate(null, new NetTillerOptions { SessionAcquireTimeout = TimeSpan.MaxValue });
		ValidateOptionsResult infinite = _validator.Validate(null, new NetTillerOptions { SessionAcquireTimeout = Timeout.InfiniteTimeSpan });

		// Assert
		Assert.True(atBound.Succeeded);
		Assert.True(infinite.Succeeded);
		Assert.Contains("SessionAcquireTimeout", Assert.Single(aboveBound.Failures!), StringComparison.Ordinal);
		Assert.Contains("SessionAcquireTimeout", Assert.Single(huge.Failures!), StringComparison.Ordinal);
	}
}
