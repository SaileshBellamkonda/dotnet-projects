// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The part of <see cref="OpenSshTargetTests"/> with the rows that call <see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class OpenSshTargetTests
{
	#region Configuration snapshot

	/// <summary>
	/// Verifies that <c>linux</c> has no configuration command of its own, so a snapshot needs the command in <see cref="ConfigRetrievalOptions"/>; with it the text
	/// comes back redacted (a secret in it is masked) and the hash covers the raw text.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task GetConfigAsync_WithACommand_ReturnsARedactedSnapshotOfItsOutput()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient redacting = TargetClient.Create(target);
		using TargetClient raw = TargetClient.Create(target, options => options.RedactConfigSecrets = false);
		ConfigRetrievalOptions retrieval = new() { Command = "echo host=edge1; echo password=hunter2pass" };
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => redacting.Client.GetConfigAsync(redacting.DeviceTarget, ConfigSource.Running, testToken));
		ConfigSnapshot redacted = await redacting.Client.GetConfigAsync(redacting.DeviceTarget, ConfigSource.Running, retrieval, testToken);
		ConfigSnapshot unredacted = await raw.Client.GetConfigAsync(raw.DeviceTarget, ConfigSource.Running, retrieval, testToken);

		// Assert
		Assert.True(redacted.IsRedacted);
		Assert.Contains("host=edge1", redacted.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2pass", redacted.Text, StringComparison.Ordinal);
		Assert.Contains("hunter2pass", unredacted.Text, StringComparison.Ordinal);
		Assert.Equal(unredacted.Sha256, redacted.Sha256);
		Assert.Equal("linux", redacted.DeviceType);
	}

	/// <summary>
	/// Verifies that the Linux driver, given a <c>RunningConfigCommand</c> through <c>UpdateLinuxDriver</c> inside <c>ConfigureDrivers</c>, makes a plain
	/// <c>GetConfigAsync</c> work on <c>linux</c>: the driver, not the call site, knows what "the configuration" of this kind of host is.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task GetConfigAsync_WithALinuxDriverThatHasARunningConfigCommand_RunsThatCommand()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(
			target,
			configureBuilder: builder => builder.ConfigureDrivers(drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/os-release")));

		// Act
		ConfigSnapshot snapshot = await host.Client.GetConfigAsync(host.DeviceTarget, ConfigSource.Running, TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains("NAME=", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(ConfigSource.Running, snapshot.Source);
		Assert.Equal(64, snapshot.Sha256.Length);
	}

	#endregion
}
