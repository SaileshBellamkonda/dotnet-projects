// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the configuration tests of a commit-model platform, plus the guard against a push that could never persist.
/// </summary>
/// <param name="deviceType">The registered device type the family tests.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class CommitConfigFamilyTests(string deviceType) : ConfigFamilyTests(deviceType)
{
	/// <summary>
	/// Verifies that a one-shot push without <c>CommitAfter</c> is refused with a <see cref="DeviceConfigException"/> that says how to fix the call, and that the
	/// refusal happens before any connection is made (the device is never touched).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_WithoutCommitAfter_IsRefusedBeforeConnecting()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DeviceType, cancellationToken: TestContext.Current.CancellationToken);
		ConfigCase config = rig.Scenario.Config!;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(rig.Target, config.Lines, new ConfigOptions(), limit.Token));

		// Assert
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Equal(0, rig.Server.AcceptedSessions);
		Assert.Empty(rig.Server.Devices);
	}
}
