// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: the configuration snapshot (<see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/>) through the real driver of
/// every platform that prints its configuration: the text is redacted by default, and the hash covers the unredacted text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedSnapshotTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	/// <summary>Gets the device types whose simulator prints a configuration with secrets in it.</summary>
	/// <returns>The theory data.</returns>
	public static TheoryData<string> RedactableDeviceTypes() => DeviceScenarios.RedactableTheoryData;

	#region GetConfigAsync

	/// <summary>
	/// Verifies that the snapshot text has every secret masked, is flagged as redacted, and that the hash covers the unredacted text: a second snapshot with
	/// redaction switched off carries the raw text and the same hash, which is the hash of its normalized text.
	/// </summary>
	/// <param name="deviceType">The registered SSH device type.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[MemberData(nameof(RedactableDeviceTypes), DisableDiscoveryEnumeration = true)]
	public async Task GetConfigAsync_ByDefault_ReturnsARedactedSnapshotWhoseHashCoversTheRawText(string deviceType)
	{
		// Arrange
		await using ScriptedRig redacting = await ScriptedRig.StartAsync(deviceType, cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedRig raw = await ScriptedRig.StartAsync(deviceType, configure: options => options.RedactConfigSecrets = false, cancellationToken: TestContext.Current.CancellationToken);
		RedactionCase redaction = redacting.Scenario.Redaction!;
		ConfigRetrievalOptions? retrieval = redaction.ExplicitCommand ? new ConfigRetrievalOptions { Command = redaction.Command } : null;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigSnapshot redacted = await Snapshot(redacting, retrieval, limit.Token);
		ConfigSnapshot unredacted = await Snapshot(raw, retrieval, limit.Token);

		// Assert
		Assert.True(redacted.IsRedacted);
		Assert.Contains(BuiltInMask, redacted.Text, StringComparison.Ordinal);
		Assert.All(redaction.Secrets, secret => Assert.DoesNotContain(secret, redacted.Text, StringComparison.Ordinal));
		Assert.False(unredacted.IsRedacted);
		Assert.All(redaction.Secrets, secret => Assert.Contains(secret, unredacted.Text, StringComparison.Ordinal));
		Assert.Equal(unredacted.Sha256, redacted.Sha256);
		Assert.Equal(ConfigHash.ComputeNormalized(unredacted.Text, deviceType, raw.Host.Services.GetRequiredService<ConfigNormalizer>()), unredacted.Sha256);
		Assert.Equal(64, redacted.Sha256.Length);
		Assert.Equal(ConfigSource.Running, redacted.Source);
		Assert.Equal(deviceType, redacted.DeviceType);
		Assert.DoesNotContain(redaction.Secrets[0], redacted.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a <c>linux</c> target has no default configuration command, so a snapshot without an explicit command is refused with a
	/// <see cref="DeviceUnsupportedException"/> instead of running a guess.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task GetConfigAsync_OnLinuxWithoutACommand_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		await using ScriptedRig rig = await ScriptedRig.StartAsync("linux", cancellationToken: TestContext.Current.CancellationToken);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act and Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.GetConfigAsync(rig.Target, ConfigSource.Running, limit.Token));
	}

	#endregion

	private static string BuiltInMask => "<redacted>";

	private static Task<ConfigSnapshot> Snapshot(ScriptedRig rig, ConfigRetrievalOptions? options, CancellationToken cancellationToken) =>
		options is null
			? rig.Client.GetConfigAsync(rig.Target, ConfigSource.Running, cancellationToken)
			: rig.Client.GetConfigAsync(rig.Target, ConfigSource.Running, options, cancellationToken);
}
