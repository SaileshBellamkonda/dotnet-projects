// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of <see cref="DeviceOpenOptions"/>: the defaults and the eager validation of the lease lifetime.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOpenOptionsTests
{
	/// <summary>
	/// Verifies the defaults: the privileged mode is entered and the lease lifetime is the one of the coordinator.
	/// </summary>
	[Fact]
	public void Defaults_EnterThePrivilegedMode_AndLeaveTheLeaseTtlToTheCoordinator()
	{
		// Act
		DeviceOpenOptions options = new();

		// Assert
		Assert.True(options.Enable);
		Assert.Null(options.LeaseTtl);
	}

	/// <summary>
	/// Verifies that a lease lifetime that is zero or negative is refused where it is set, not later when the lease is requested.
	/// </summary>
	/// <param name="seconds">The lifetime in seconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void LeaseTtl_ThatIsNotPositive_IsRefusedAtOnce(int seconds)
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceOpenOptions { LeaseTtl = TimeSpan.FromSeconds(seconds) });
	}

	/// <summary>
	/// Verifies that a positive lifetime is kept, that a derived copy keeps it, and that a derived copy is validated too.
	/// </summary>
	[Fact]
	public void LeaseTtl_ThatIsPositive_IsKept_AndSurvivesAWithExpression()
	{
		// Arrange
		DeviceOpenOptions options = new() { LeaseTtl = TimeSpan.FromMinutes(2) };

		// Act
		DeviceOpenOptions derived = options with { Enable = false };

		// Assert
		Assert.Equal(TimeSpan.FromMinutes(2), options.LeaseTtl);
		Assert.Equal(TimeSpan.FromMinutes(2), derived.LeaseTtl);
		Assert.False(derived.Enable);
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => options with { LeaseTtl = TimeSpan.Zero });
	}
}
