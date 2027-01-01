// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: one show command, and the enable (or <c>sudo</c>) elevation, through the real driver of every platform that owns a simulator.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedCommandTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>Gets the registered device types that own a simulator (an alias resolves to the same driver and is covered by the probe test; see <see cref="RegisteredScenarios"/>).</summary>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> PrimaryDeviceTypes() => RegisteredScenarios.Primary;

	/// <summary>Gets the registered device types that have an enable mode, or <c>sudo</c> on <c>linux</c>.</summary>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> EnableDeviceTypes() => RegisteredScenarios.WithEnable;

	#region SendCommandAsync

	/// <summary>
	/// Verifies that one show command runs through the real driver and that its output comes back without the echoed command and the prompt.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(PrimaryDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task SendCommandAsync_OverRealSsh_ReturnsTheShowOutput(string deviceType)
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(deviceType, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(rig.Scenario.ShowCommand, result.Output, StringComparison.Ordinal);
		Assert.False(string.IsNullOrWhiteSpace(result.Prompt));
		Assert.DoesNotContain(result.Prompt!, result.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Enable

	/// <summary>
	/// Verifies that a client with a secret elevates on connect (the prompt changes from the user prompt to the privileged prompt) and a client without one stays
	/// unprivileged, so the elevation is the secret's doing and not the simulator's default.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(EnableDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task SendCommandAsync_WithASecret_ElevatesTheSession(string deviceType)
	{
		// Arrange
		await using ScriptedRig elevated = await ScriptedRig.StartAsync(deviceType, withSecret: true, cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedRig plain = await ScriptedRig.StartAsync(deviceType, withSecret: false, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult withSecret = await elevated.Client.SendCommandAsync(elevated.Target, elevated.Scenario.ShowCommand, cancellationToken: limit.Token);
		CommandResult withoutSecret = await plain.Client.SendCommandAsync(plain.Target, plain.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"[{deviceType}] with secret: '{withSecret.Prompt}', without: '{withoutSecret.Prompt}'");
		Assert.EndsWith(elevated.Scenario.PromptAfterEnable, withSecret.Prompt, StringComparison.Ordinal);
		Assert.EndsWith(plain.Scenario.PromptBeforeEnable, withoutSecret.Prompt, StringComparison.Ordinal);
	}

	#endregion
}
