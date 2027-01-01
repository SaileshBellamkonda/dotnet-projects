// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: configuration mode through the real driver of one platform, over a real SSH connection: valid lines reach the device, and a line the device
/// refuses surfaces as a <see cref="DeviceConfigException"/> that names it.
/// </summary>
/// <remarks>
/// Each platform is a subclass, so xunit runs the platforms in parallel: the drivers of some platforms wait in real time (a quiet period of a couple of
/// seconds per connection), which would add up in a theory whose rows run one after the other.
/// </remarks>
/// <param name="deviceType">The registered device type the family tests.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class ConfigFamilyTests(string deviceType)
{
	/// <summary>The hard limit of every test of the family, in milliseconds.</summary>
	protected const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>Gets the registered device type under test.</summary>
	protected string DeviceType { get; } = deviceType;

	/// <summary>
	/// Verifies that valid lines reach the device in configuration mode and, on a commit-model platform, are activated by the commit the options ask for.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_WithValidLines_AppliesThemOnTheDevice()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DeviceType, cancellationToken: TestContext.Current.CancellationToken);
		ConfigCase config = rig.Scenario.Config!;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(rig.Target, config.Lines, config.Options, limit.Token);

		// Assert
		ScriptedDevice device = Assert.Single(rig.Server.Devices);
		Assert.False(result.ErrorDetected);
		Assert.All(config.Lines, line => Assert.Contains(line, device.Applied));
		Assert.All(config.Lines, line => Assert.Contains(line, device.Running));
		Assert.Equal(config.CommitModel, result.Committed);
		Assert.Equal(config.CommitModel, device.Commits.Count > 0);

		// The client returns right after it wrote the logout and closed the connection; the server's pump may not have processed that line yet.
		Assert.True(await Eventually.TrueAsync(() => device.LoggedOut, TestTime.Soon, limit.Token), "The client did not close the session it opened.");
	}

	/// <summary>
	/// Verifies that a refused line, found through the error pattern, ends the push with a <see cref="DeviceConfigException"/> that names the line and the
	/// matched error, that nothing is committed, and that the session slot is released so the next operation on the device works.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_WithARefusedLine_ThrowsDeviceConfigExceptionNamingTheLine()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(DeviceType);
		ConfigCase config = scenario.Config!;
		await using ScriptedRig rig = await ScriptedRig.StartAsync(DeviceType, customizeDevice: device => Assert.True(device.Rejected!.Add(config.RejectedLine)), cancellationToken: TestContext.Current.CancellationToken);
		ConfigOptions options = config.Options with { ErrorPattern = config.ErrorPattern };
		string[] lines = [.. config.Lines, config.RejectedLine];
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(rig.Target, lines, options, limit.Token));
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.True(rig.Server.AcceptedSessions > 0, "The exception came from a pre-flight check, not from the device: the refused line never reached it.");
		Assert.Equal(config.RejectedLine, failure.Command);
		Assert.False(string.IsNullOrWhiteSpace(failure.MatchedError));
		Assert.DoesNotContain(config.RejectedLine, failure.Message, StringComparison.Ordinal);
		Assert.All(rig.Server.Devices, device => Assert.Empty(device.Commits));
		Assert.Contains(scenario.ShowExpected, next.Output, StringComparison.Ordinal);
	}
}
