// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the property of the <c>fortinet</c> driver that tells whether its cleanup restores a setting of the device, read through the driver of the session, which only the test project of the core can see.
/// </summary>
/// <remarks>The model is checked against the scripted device only; it is not verified against a FortiGate. The other tests of the decisions of the driver are in the test project of the package.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetRecoveryTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that a session that switched the console output from paging to standard says its cleanup restores a setting of the device.
	/// </summary>
	[Fact]
	public async Task CleanupRestoresDeviceSettings_AfterSwitchingTheOutputFromMoreToStandard_IsTrue()
	{
		// Arrange
		FortinetScript device = new(outputMode: "more");
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", device.Attach(_time), _time);

		// Act
		bool restores = session.Driver.CleanupRestoresDeviceSettings;

		// Assert
		Assert.True(restores);
	}

	/// <summary>
	/// Verifies that a session that found the console output at standard has nothing to restore.
	/// </summary>
	[Fact]
	public async Task CleanupRestoresDeviceSettings_WhenTheOutputWasAlreadyStandard_IsFalse()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", device.Attach(_time), _time);

		// Act
		bool restores = session.Driver.CleanupRestoresDeviceSettings;

		// Assert
		Assert.False(restores);
	}
}
