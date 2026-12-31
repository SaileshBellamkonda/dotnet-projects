// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the connection probe and host-key pinning for every SSH device type of the registry, over a real SSH connection to an in-process
/// SSH server whose shell is a transcript simulator of the platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedProbeTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>Gets every SSH device type of the catalogue that the registry supports, aliases included (see <see cref="RegisteredScenarios"/>).</summary>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> AllDeviceTypes() => RegisteredScenarios.All;

	#region TestConnectionAsync

	/// <summary>
	/// Verifies that the probe connects to the device type, reports the prompt and the server version, and reports the host key that the Strict pin
	/// accepted, which is the fingerprint the server computed for its own key.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(AllDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task TestConnectionAsync_OverRealSsh_ReportsThePinnedHostKey(string deviceType)
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync(deviceType, cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceProbeResult probe = await rig.Client.TestConnectionAsync(rig.Target, limit.Token);

		// Assert
		Assert.True(probe.Connected, probe.Error);
		Assert.False(string.IsNullOrWhiteSpace(probe.Prompt));
		Assert.Equal(deviceType, probe.DeviceType);
		Assert.Equal(InProcessSshHost.Identification, probe.ServerVersion);
		Assert.Equal("ecdsa-sha2-nistp256", probe.HostKeyName);
		Assert.Equal(ScriptedSshServer.HostKeyFingerprintSha256, probe.HostKeyFingerprintSha256);
		Assert.Contains("vt100 511x1000", rig.Server.PtyRequests);
		Assert.Equal([ScriptedCredentials.USER], rig.Server.Logins);
	}

	#endregion
}
