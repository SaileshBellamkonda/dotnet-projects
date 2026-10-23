// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The part of <see cref="NetTillerClientTests"/> with the rows of <c>GetConfigAsync</c> and of the unredacted configuration of a session. The rows on an IOS device also use the Cisco IOS platform.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerClientTests
{
	#region GetConfigAsync

	private const string CISCO_SECRET_LINE = "enable secret 5 $1$abcd$hashvalue";

	private static void ConfigureCiscoRunningConfig(Harness h, params IEnumerable<string> extraLines)
	{
		h.Farm.CiscoStartsPrivileged = true;
		h.Farm.ConfigureCisco = device => device.ShowOutputs["show running-config"] = ["hostname router", CISCO_SECRET_LINE, .. extraLines, "end"];
	}

	/// <summary>
	/// Verifies that by default the snapshot text has its secret lines masked, that the rest of the text is kept, and that the snapshot says where it came from.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_ByDefault_ReturnsRedactedTextAndDescribesTheSnapshot()
	{
		// Arrange
		Harness h = CreateHarness();
		ConfigureCiscoRunningConfig(h);

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("$1$abcd$hashvalue", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("enable secret 5 " + ConfigRedactor.MASK, snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("hostname router", snapshot.Text, StringComparison.Ordinal);
		Assert.True(snapshot.IsRedacted);
		Assert.Equal(ConfigSource.Running, snapshot.Source);
		Assert.Equal("cisco_ios", snapshot.DeviceType);
		Assert.Equal(ConfigHash.HEX_LENGTH, snapshot.Sha256.Length);
	}

	/// <summary>
	/// Verifies that turning <see cref="NetTillerOptions.RedactConfigSecrets"/> off returns the text as the device printed it and reports that it was not redacted.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRedactionOff_ReturnsTheRawTextAndSaysSo()
	{
		// Arrange
		Harness h = CreateHarness(static o => o.RedactConfigSecrets = false);
		ConfigureCiscoRunningConfig(h);

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);

		// Assert
		Assert.Contains(CISCO_SECRET_LINE, snapshot.Text, StringComparison.Ordinal);
		Assert.False(snapshot.IsRedacted);
	}

	/// <summary>
	/// Verifies that the extra secret patterns of the options are applied to the snapshot text, on top of the built-in rules.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithExtraSecretLinePatterns_MasksTheirLines()
	{
		// Arrange
		Harness h = CreateHarness(static o => o.SecretLinePatterns.Add(@"^\s*monitoring-token\s+(?<secret>\S+)"));
		ConfigureCiscoRunningConfig(h, "monitoring-token abc123def");

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain("abc123def", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("monitoring-token " + ConfigRedactor.MASK, snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the hash is that of the normalized <em>unredacted</em> text, and is the same whether or not the text is redacted.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_Hash_IsOverTheNormalizedUnredactedTextInBothModes()
	{
		// Arrange
		Harness redacting = CreateHarness();
		ConfigureCiscoRunningConfig(redacting);
		Harness raw = CreateHarness(static o => o.RedactConfigSecrets = false);
		ConfigureCiscoRunningConfig(raw);

		// Act
		ConfigSnapshot redacted = await redacting.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);
		ConfigSnapshot unredacted = await raw.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);
		string device = await redacting.Client.ExecuteAsync(_ciscoTarget, (session, token) => session.GetConfigAsync(ConfigSource.Running, token), Ct);

		// Assert
		Assert.NotEqual(redacted.Text, unredacted.Text);
		Assert.Equal(unredacted.Sha256, redacted.Sha256);
		Assert.Equal(ConfigHash.ComputeNormalized(device, "cisco_ios", HostNormalizer.Instance), redacted.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(redacted.Text, "cisco_ios", HostNormalizer.Instance), redacted.Sha256);
	}

	/// <summary>
	/// Verifies that a rotated secret changes the hash although the redacted texts are equal, so drift detection sees it.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_RotatedSecret_ChangesTheHashButNotTheRedactedText()
	{
		// Arrange
		Harness before = CreateHarness();
		before.Farm.CiscoStartsPrivileged = true;
		before.Farm.ConfigureCisco = static device => device.ShowOutputs["show running-config"] = ["hostname router", "enable secret 5 $1$abcd$oldvalue", "end"];
		Harness after = CreateHarness();
		after.Farm.CiscoStartsPrivileged = true;
		after.Farm.ConfigureCisco = static device => device.ShowOutputs["show running-config"] = ["hostname router", "enable secret 5 $1$abcd$newvalue", "end"];

		// Act
		ConfigSnapshot first = await before.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);
		ConfigSnapshot second = await after.Client.GetConfigAsync(_ciscoTarget, cancellationToken: Ct);

		// Assert
		Assert.Equal(first.Text, second.Text);
		Assert.NotEqual(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that the startup configuration can be requested and that the snapshot names it as its source.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithStartupSource_ReadsTheStartupConfiguration()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;
		h.Farm.ConfigureCisco = static device => device.ShowOutputs["show startup-config"] = ["hostname startup-router"];

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_ciscoTarget, ConfigSource.Startup, Ct);

		// Assert
		Assert.Contains("startup-router", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(ConfigSource.Startup, snapshot.Source);
	}

	/// <summary>
	/// Verifies that the raw, unredacted text stays available through <see cref="INetTillerClient.ExecuteAsync{T}"/> and the session, whatever the redaction option says.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_SessionGetConfigAsync_ReturnsTheUnredactedText()
	{
		// Arrange
		Harness h = CreateHarness();
		ConfigureCiscoRunningConfig(h);

		// Act
		string raw = await h.Client.ExecuteAsync(_ciscoTarget, (session, token) => session.GetConfigAsync(ConfigSource.Running, token), Ct);

		// Assert
		Assert.True(h.Options.RedactConfigSecrets);
		Assert.Contains(CISCO_SECRET_LINE, raw, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a platform without a configuration command (Linux) is read with the command the caller names, and that the snapshot is labelled with the source that was asked for.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnLinuxWithAnExplicitCommand_RunsThatCommand()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.ConfigureLinux = static shell => shell.Outputs["cat /etc/ssh/sshd_config"] = ["PermitRootLogin no", "PasswordAuthentication no"];

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_linuxTarget, ConfigSource.Running, new ConfigRetrievalOptions { Command = "cat /etc/ssh/sshd_config" }, Ct);

		// Assert
		Assert.Contains("PermitRootLogin no", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal("linux", snapshot.DeviceType);
		Assert.Equal(ConfigHash.ComputeNormalized("PermitRootLogin no\nPasswordAuthentication no", "linux", HostNormalizer.Instance), snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that an explicit command also replaces the driver's command on a platform that has one.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAnExplicitCommandOnACiscoDevice_RunsThatCommandInsteadOfTheDrivers()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.CiscoStartsPrivileged = true;
		h.Farm.ConfigureCisco = static device => device.ShowOutputs["show running-config | section bgp"] = ["router bgp 65000"];

		// Act
		ConfigSnapshot snapshot = await h.Client.GetConfigAsync(_ciscoTarget, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config | section bgp" }, Ct);

		// Assert
		Assert.Contains("router bgp 65000", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device type without a configuration command fails before anything is opened, with guidance that names the option that supplies one.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("linux")]
	[InlineData("generic")]
	public async Task GetConfigAsync_WithoutACommandForADeviceTypeThatHasNone_IsUnsupportedWithGuidance(string deviceType)
	{
		// Arrange
		Harness h = CreateHarness();
		DeviceTarget target = new(HOST, DeviceType: deviceType);

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.GetConfigAsync(target, cancellationToken: Ct));

		// Assert
		Assert.Contains("ConfigRetrievalOptions.Command", exception.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, exception.Message, StringComparison.Ordinal);
		Assert.Empty(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the same guidance is given for an unsupported source (the startup configuration on a platform that has only a running one), also without a connection.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAnUnsupportedSource_IsUnsupportedWithGuidance()
	{
		// Arrange
		Harness h = CreateHarness();
		DeviceTarget target = new(HOST, DeviceType: "juniper_junos");

		// Act
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.GetConfigAsync(target, ConfigSource.Startup, Ct));

		// Assert
		Assert.Contains("ConfigRetrievalOptions.Command", exception.Message, StringComparison.Ordinal);
		Assert.Empty(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that a null target or null options is rejected.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithNullArguments_Throws()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.GetConfigAsync(null!, ConfigSource.Running, new ConfigRetrievalOptions(), Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.GetConfigAsync(_linuxTarget, ConfigSource.Running, null!, Ct));
	}

	#endregion
}
