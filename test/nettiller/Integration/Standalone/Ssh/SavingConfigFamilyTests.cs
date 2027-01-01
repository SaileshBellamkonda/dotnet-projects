// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the configuration tests of a platform that saves with a command of its own, plus <c>SaveAfter</c>.
/// </summary>
/// <param name="deviceType">The registered device type the family tests.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class SavingConfigFamilyTests(string deviceType) : ConfigFamilyTests(deviceType)
{
	/// <summary>
	/// Verifies that <c>SaveAfter</c> saves the configuration once.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_WithSaveAfter_SavesTheConfigurationOnce()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DeviceType, cancellationToken: TestContext.Current.CancellationToken);
		ConfigCase config = rig.Scenario.Config!;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(rig.Target, config.Lines, config.Options with { SaveAfter = true }, limit.Token);

		// Assert
		ScriptedDevice device = Assert.Single(rig.Server.Devices);
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.All(config.Lines, line => Assert.Contains(line, device.Applied));
	}
}
