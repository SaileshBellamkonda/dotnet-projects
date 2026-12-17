// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

public sealed partial class LockoutGuardTests
{
	/// <summary>
	/// Verifies that a reset of a device clears its count and its cooldown, for every set of credentials, ignoring the case of the identity, tells whether it held anything, and leaves the other devices as they are.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_ForgetsEveryPairOfTheDevice_AndNoOtherDevice()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt("Device-A:22"), 3);
		await RefuseAsync(guard, Attempt("device-a:22", "fingerprint-2"), 1);
		await RefuseAsync(guard, Attempt("device-b:22"), 3);
		await RefuseAsync(guard, Attempt("device-a:222"), 3);
		await RefuseAsync(guard, Attempt("my-device-a:22"), 3);

		// Act
		bool reset = guard.Reset("DEVICE-A:22");

		// Assert
		Assert.True(reset);
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		Assert.Equal(0, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf(DEVICE, "fingerprint-2"));
		Assert.False((await AskAsync(guard, Attempt("device-b:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-a:222"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("my-device-a:22"), Ct)).Allowed);
		Assert.Equal(3, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a reset names a device exactly as the identity of the device is built, which is trimmed: white space around the name does not make a reset miss the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_WithWhiteSpaceAroundTheDevice_MatchesTheTrimmedIdentity()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 1);
		await RefuseAsync(guard, Attempt(), 1);

		// Act
		bool reset = guard.Reset("  device-a:22\t");

		// Assert
		Assert.True(reset);
		Assert.Equal(0, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that the guard counts again from zero after a reset: the next refusals need the whole limit to lock the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_StartsTheCountAgainFromZero()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);
		_ = guard.Reset(DEVICE);

		// Act
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.True((await AskAsync(guard, Attempt(), Ct)).Allowed);
		await RefuseAsync(guard, Attempt(), 1);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a reset of a device the guard holds nothing for says so and changes nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Reset_OfADeviceWithoutHistory_ReturnsFalse_AndChangesNothing()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		bool reset = guard.Reset("device-b:22");

		// Assert
		Assert.False(reset);
		Assert.Equal(1, guard.TrackedEntries);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a reset refuses a device that is missing, empty or blank.
	/// </summary>
	[Fact]
	public void Reset_WithoutADevice_Throws()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider());

		// Act and Assert
		Assert.Equal("device", Assert.Throws<ArgumentNullException>(() => guard.Reset(null!)).ParamName);
		Assert.Equal("device", Assert.Throws<ArgumentException>(() => guard.Reset(string.Empty)).ParamName);
		Assert.Equal("device", Assert.Throws<ArgumentException>(() => guard.Reset("  ")).ParamName);
	}

	/// <summary>
	/// Verifies that the guard refuses a missing attempt and a missing outcome, and a missing option set or clock when it is created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Members_WithoutTheirArguments_Throw()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider());

		// Act and Assert
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.EvaluateAsync(null!, Ct))).ParamName);
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(null!, Connected()))).ParamName);
		Assert.Equal("outcome", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(Attempt(), null!))).ParamName);
		Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new DeviceLockoutGuard(null!, new ManualTimeProvider())).ParamName);
		Assert.Equal("time", Assert.Throws<ArgumentNullException>(() => new DeviceLockoutGuard(new LockoutGuardOptions(), null!)).ParamName);
	}

	/// <summary>
	/// Verifies that the key of a pair prints neither the device nor the fingerprint, so a log of a key cannot leak either.
	/// </summary>
	[Fact]
	public void AttemptKey_ToString_PrintsNeitherTheDeviceNorTheFingerprint()
	{
		// Arrange
		DeviceLockoutGuard.AttemptKey key = new("secret-device-name:22", "secret-fingerprint-value");

		// Act
		string text = key.ToString();

		// Assert
		Assert.DoesNotContain("secret-device-name", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-fingerprint-value", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two keys of the same device, whatever the case of its identity, and the same fingerprint are equal as keys and as objects, and that another device or another fingerprint is not.
	/// </summary>
	[Fact]
	public void AttemptKey_Equals_ComparesTheDeviceIgnoringCase_AndTheFingerprintExactly()
	{
		// Arrange
		DeviceLockoutGuard.AttemptKey key = new("Device-A:22", "fingerprint-1");

		// Act and Assert
		Assert.True(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-a:22", "fingerprint-1")));
		Assert.True(key.Equals(new DeviceLockoutGuard.AttemptKey("DEVICE-A:22", "fingerprint-1")));
		Assert.False(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-a:22", "Fingerprint-1")));
		Assert.False(key.Equals((object)new DeviceLockoutGuard.AttemptKey("device-b:22", "fingerprint-1")));
		Assert.False(key.Equals("Device-A:22"));
		Assert.Equal(key.GetHashCode(), new DeviceLockoutGuard.AttemptKey("device-a:22", "fingerprint-1").GetHashCode());
	}
}
