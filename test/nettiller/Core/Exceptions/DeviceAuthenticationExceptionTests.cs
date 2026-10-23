// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests of <see cref="DeviceAuthenticationException"/>: the discriminator that separates a refusal by the device from every other authentication failure, and the lockout refinement of its failure kind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceAuthenticationExceptionTests
{
	/// <summary>
	/// Verifies that no form of the constructor marks the exception as a refusal by the device: a throw site counts only when it says so.
	/// </summary>
	[Fact]
	public void IsDeviceRefusal_ByDefault_IsFalseForEveryConstructor()
	{
		// Act
		DeviceAuthenticationException[] exceptions =
		[
			new(),
			new("message"),
			new("message", new InvalidOperationException("cause")),
		];

		// Assert
		Assert.All(exceptions, static exception => Assert.False(exception.IsDeviceRefusal));
	}

	/// <summary>
	/// Verifies that a throw site sets the discriminator with an object initializer and that doing so changes nothing else about the classification.
	/// </summary>
	[Fact]
	public void IsDeviceRefusal_WhenTheThrowSiteSetsIt_IsKeptAndTheClassificationIsUnchanged()
	{
		// Act
		DeviceAuthenticationException refusal = new("refused") { IsDeviceRefusal = true };
		DeviceAuthenticationException local = new("not configured");

		// Assert
		Assert.True(refusal.IsDeviceRefusal);
		Assert.Equal(local.FailureKind, refusal.FailureKind);
		Assert.Equal(local.IsRetriable, refusal.IsRetriable);
		Assert.Equal(local.DeviceStateImpact, refusal.DeviceStateImpact);
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, refusal.FailureKind);
		Assert.False(refusal.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies the lockout refinement: the kind is the lockout guard, the table's retriability (not retriable) and impact (the device was not touched) are unchanged, the type is still the authentication
	/// exception, and the exception is not itself a refusal by the device, so it never counts toward the limit that raised it.
	/// </summary>
	[Fact]
	public void FailureKind_WhenRefinedToTheLockoutGuard_IsTheLockoutGuardWithTheRowOfTheType()
	{
		// Act
		DeviceAuthenticationException lockout = new("locked out") { FailureKind = NetTillerFailureKind.LockoutGuard };

		// Assert
		Assert.IsAssignableFrom<DeviceConnectionException>(lockout);
		Assert.Equal(NetTillerFailureKind.LockoutGuard, lockout.FailureKind);
		Assert.False(lockout.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, lockout.DeviceStateImpact);
		Assert.False(lockout.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that the lockout kind lives on the exception and not in the table: the same type without the refinement is still an authentication failure, so the kind is never derived from the type alone.
	/// </summary>
	[Fact]
	public void FailureKind_WithoutTheRefinement_IsAuthenticationFailed()
	{
		// Act
		DeviceAuthenticationException plain = new("refused") { IsDeviceRefusal = true };

		// Assert
		Assert.Equal(NetTillerFailureKind.AuthenticationFailed, plain.FailureKind);
		Assert.NotEqual(NetTillerFailureKind.LockoutGuard, plain.FailureKind);
	}
}
