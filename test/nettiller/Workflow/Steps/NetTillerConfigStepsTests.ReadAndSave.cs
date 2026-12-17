// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigStepsTests
{
	#region GetConfigV2Async

	/// <summary>
	/// Verifies that the fake client hashes with the normalizer of a host that added the default drivers, as a real client does: two exports of a RouterOS device that differ only in the date of their header have the same hash, which the normalizer made with the public
	/// constructor cannot make, because it knows no data of a driver package.
	/// </summary>
	[Fact]
	public async Task FakeClient_GetConfigAsync_OfARouterOsExportWithAnotherHeaderDate_HasTheSameHash()
	{
		// Arrange
		const string FIRST = "# 2026-10-31 06:25:31 by RouterOS 7.23.8\r\n/system identity\r\nset name=r1\r\n";
		const string SECOND = "# 2027-02-03 04:05:06 by RouterOS 7.23.8\r\n/system identity\r\nset name=r1\r\n";
		DeviceTarget target = new(TestHarness.HOST, DeviceType: "mikrotik_routeros");
		FakeNetTillerClient first = new() { OnGetConfig = (_, _) => Task.FromResult(FIRST) };
		FakeNetTillerClient second = new() { OnGetConfig = (_, _) => Task.FromResult(SECOND) };

		// Act
		ConfigSnapshot snapshotOfFirst = await first.GetConfigAsync(target, ConfigSource.Running, TestContext.Current.CancellationToken).ConfigureAwait(true);
		ConfigSnapshot snapshotOfSecond = await second.GetConfigAsync(target, ConfigSource.Running, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(snapshotOfFirst.Sha256, snapshotOfSecond.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(FIRST, "mikrotik_routeros", new ConfigNormalizer()), ConfigHash.ComputeNormalized(SECOND, "mikrotik_routeros", new ConfigNormalizer()));
	}

	/// <summary>
	/// Verifies the snapshot the step returns for a client that hashes the normalized unredacted text and redacts the text: the hash and the redaction flag arrive as the client set them, and the text is scrubbed and capped.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_ReturnsRedactedTextAndHashOfUnredactedNormalizedText()
	{
		// Arrange
		string config = $"! Last configuration change at 10:00:00 UTC Mon Jan 1 2024\r\nhostname r1\r\nenable secret 5 $1$abc\r\nbanner {TestHarness.PASSWORD}\r\nend\r\n";
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(config) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);
		string expectedHash = ConfigHash.ComputeNormalized(config, "cisco_ios", _normalizer);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedHash, snapshot.Sha256);
		Assert.Equal(64, snapshot.Sha256.Length);
		Assert.True(snapshot.Redacted);
		Assert.False(snapshot.Truncated);
		Assert.DoesNotContain("$1$abc", snapshot.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, snapshot.Text, StringComparison.Ordinal);
		Assert.Contains($"enable secret 5 {ConfigRedactor.MASK}", snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("hostname r1", snapshot.Text, StringComparison.Ordinal);
		Assert.Equal(snapshot.Text.Length, snapshot.Length);
		Assert.Equal(DeviceConfigSource.Running, snapshot.Source);
		Assert.Equal(ConfigSource.Running, Assert.Single(client.ConfigReads).Source);
		Assert.NotEqual(ConfigHash.ComputeNormalized(snapshot.Text, "cisco_ios", _normalizer), snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that the hash is unaffected by volatile header lines and line endings.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_HashIgnoresVolatileLinesAndLineEndings()
	{
		// Arrange
		string[] reads = ["! Last configuration change at 10:00:00 UTC Mon Jan 1 2024\r\nhostname r1\r\nend", "! Last configuration change at 12:34:56 UTC Tue Jan 2 2024\nhostname r1\nend\n"];
		int index = 0;
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(reads[index++]) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigSnapshotV2 first = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceConfigSnapshotV2 second = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that the text is capped, flagged, and that the hash and length still describe the full configuration.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_LongConfig_IsCappedButHashedInFull()
	{
		// Arrange
		string config = string.Join('\n', Enumerable.Range(0, 200).Select(static i => $"vlan {i}"));
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(config) };
		NetTillerConfigSteps steps = TestHarness.Configs(client, TestHarness.StepOptions(o => o.MaxConfigLength = 50));

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(50, snapshot.Text.Length);
		Assert.True(snapshot.Truncated);
		Assert.Equal(config.Length, snapshot.Length);
		Assert.Equal(ConfigHash.ComputeNormalized(config, "cisco_ios", _normalizer), snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that turning redaction off is reported and skips redaction, while configured secrets are still scrubbed.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_RedactionDisabled_ReportsAndStillScrubsConfiguredSecrets()
	{
		// Arrange
		string config = $"enable secret 5 $1$abc\nbanner {TestHarness.PASSWORD}";
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult(config) };
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.RedactConfigSecrets = false));

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.False(snapshot.Redacted);
		Assert.Contains("$1$abc", snapshot.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the worker's extra secret line patterns are honored and the startup source is mapped.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_ExtraSecretPatternsAndStartupSource()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult("hostname r1\nwifi-code hello\nend") };
		NetTillerOptions core = TestHarness.CoreOptions();
		core.SecretLinePatterns.Add("^wifi-code");
		NetTillerConfigSteps steps = TestHarness.Configs(client, coreOptions: core);

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2 { Source = DeviceConfigSource.Startup }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal($"hostname r1\n{ConfigRedactor.MASK}\nend", snapshot.Text);
		Assert.Equal(DeviceConfigSource.Startup, snapshot.Source);
		Assert.Equal(ConfigSource.Startup, Assert.Single(client.ConfigReads).Source);
	}

	/// <summary>
	/// Verifies that the step takes the hash and the redaction flag from the client's snapshot and computes neither itself, and that it only scrubs the configured
	/// secrets from the text and caps it (the length still describes the whole scrubbed text).
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_TakesTheHashAndTheFlagFromTheClientsSnapshot_AndOnlyScrubsAndCapsTheText()
	{
		// Arrange
		string clientHash = new('A', 64);
		string text = $"hostname r1\nbanner {TestHarness.PASSWORD}\n{new string('x', 100)}";
		FakeNetTillerClient client = new()
		{
			OnGetConfigSnapshot = (_, source) => Task.FromResult(new ConfigSnapshot { Text = text, Sha256 = clientHash, Source = source, IsRedacted = false, DeviceType = "cisco_ios" }),
		};
		NetTillerConfigSteps steps = TestHarness.Configs(client, TestHarness.StepOptions(o => o.MaxConfigLength = 60));

		// Act
		DeviceConfigSnapshotV2 snapshot = await steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(clientHash, snapshot.Sha256);
		Assert.NotEqual(ConfigHash.ComputeNormalized(text, "cisco_ios", _normalizer), snapshot.Sha256);
		Assert.False(snapshot.Redacted);
		Assert.True(snapshot.Truncated);
		Assert.Equal(60, snapshot.Text.Length);
		Assert.True(snapshot.Length > snapshot.Text.Length);
		Assert.DoesNotContain(TestHarness.PASSWORD, snapshot.Text, StringComparison.Ordinal);
		Assert.StartsWith("hostname r1\nbanner ", snapshot.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a read failure surfaces as a coded failure.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_ReadFailure_BecomesCodedFailure()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => throw new DeviceBusyException("all sessions in use") };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:DeviceBusy] all sessions in use", failure.Message);
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
	}

	#endregion

	#region Save and commit

	/// <summary>
	/// Verifies that a save is a configuration call with no lines that only saves.
	/// </summary>
	[Fact]
	public async Task SaveConfigV2Async_SendsSaveOnlyCall()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept(saved: true) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigSaveResultV2 result = await steps.SaveConfigV2Async(new DeviceConfigSaveRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(TimeSpan.FromSeconds(2), result.Duration);
		(_, IReadOnlyList<string> lines, ConfigOptions? options) = Assert.Single(client.Configs);
		Assert.Empty(lines);
		Assert.False(options!.EnterConfigMode);
		Assert.False(options.ExitConfigMode);
		Assert.True(options.SaveAfter);
		Assert.False(options.CommitAfter);
	}

	/// <summary>
	/// Verifies that a commit is a configuration call with no lines that only commits, with its comment.
	/// </summary>
	[Fact]
	public async Task CommitConfigV2Async_SendsCommitOnlyCall()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept(committed: true) };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		DeviceConfigCommitResultV2 result = await steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2 { Comment = "nightly" }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Committed);
		(_, IReadOnlyList<string> lines, ConfigOptions? options) = Assert.Single(client.Configs);
		Assert.Empty(lines);
		Assert.True(options!.CommitAfter);
		Assert.False(options.SaveAfter);
		Assert.Equal("nightly", options.CommitComment);
	}

	/// <summary>
	/// Verifies that a confirmed commit is refused, and null requests are rejected.
	/// </summary>
	[Fact]
	public async Task CommitAndSave_InvalidRequests_Fail()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2 { ConfirmedCommitMinutes = 3 }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.CommitConfigV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.SaveConfigV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => steps.GetConfigV2Async(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	#endregion

	#region GetConfigV2Async refusals

	/// <summary>
	/// Verifies that a configuration read that Core refuses (a blank reply, or one that reads as a rejection such as <c>% Invalid input</c>) is a
	/// non-retriable <c>ConfigRejected</c> failure, never a snapshot: a backup must not record an error message as the configuration.
	/// </summary>
	[Fact]
	public async Task GetConfigV2Async_WhenCoreRefusesTheReply_FailsConfigRejectedInsteadOfReturningASnapshot()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => throw new DeviceConfigException("The device did not return a configuration.") };
		NetTillerConfigSteps steps = TestHarness.Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	#endregion
}
