// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class TokenBucketGuardTests
{
	/// <summary>
	/// Verifies that an attempt that a later guard refused gives its token back, once, and that the device can then make the attempt it would have been refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForAnAttemptThatWasNeverMade_GivesTheTokenBack()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));

		// Act
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(1, allowed);
	}

	/// <summary>
	/// Verifies that an attempt that connected, failed or was canceled keeps its token, because the device may have been contacted.
	/// </summary>
	/// <param name="result">How the attempt ended.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionAttemptResult.Connected)]
	[InlineData(ConnectionAttemptResult.Failed)]
	[InlineData(ConnectionAttemptResult.Cancelled)]
	public async Task Observe_ForAnAttemptThatMayHaveReachedTheDevice_KeepsTheToken(ConnectionAttemptResult result)
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.Equal(2, await AllowedInARowAsync(guard, attempt));

		// Act
		await TellAsync(guard, attempt, result);
		bool allowed = (await AskAsync(guard, attempt)).Allowed;

		// Assert
		Assert.False(allowed);
	}

	/// <summary>
	/// Verifies that a token that is given back never lifts a bucket above its burst: repeated returns to a bucket that is not empty leave it with the burst and no more.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForAnAttemptThatWasNeverMade_NeverRaisesABucketAboveTheBurst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 2);
		ConnectionAttempt attempt = Attempt();
		Assert.True((await AskAsync(guard, attempt)).Allowed);

		// Act
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(2, allowed);
	}

	/// <summary>
	/// Verifies that telling the guard about an attempt for a device that has no bucket (it was dropped, or never made) creates nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_ForADeviceWithoutABucket_CreatesNoBucket()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock);

		// Act
		await TellAsync(guard, Attempt(), ConnectionAttemptResult.NotAttempted);

		// Assert
		Assert.Equal(0, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that a function that finds the site and throws does not make the guard throw while it learns: the guard has nothing to give back and says nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Observe_WhenTheSiteCannotBeFound_DoesNotThrow()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, siteOf: static _ => throw new InvalidOperationException("site lookup broke"));

		// Act
		Exception? failure = await Record.ExceptionAsync(async () => await TellAsync(guard, Attempt(), ConnectionAttemptResult.NotAttempted));

		// Assert
		Assert.Null(failure);
	}
}
