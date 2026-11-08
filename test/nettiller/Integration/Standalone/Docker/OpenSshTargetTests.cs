// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T2: the read-only public-API tests against a real OpenSSH server (a Testcontainers <c>linuxserver/openssh-server</c> container, or the bring-your-own host of
/// <c>NETTILLER_IT_HOST</c>). They skip with a reason when there is no server, and change nothing on it, so they are the ones that also run against a bring-your-own host.
/// </summary>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class OpenSshTargetTests(SshTargetFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	#region Connection and host key

	/// <summary>
	/// Verifies the probe against the real server with the pinned key: it connects, reports the OpenSSH banner and a prompt, and reports the key that was pinned.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TestConnectionAsync_WithThePinnedKey_ReportsThePromptTheVersionAndTheKey()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceProbeResult probe = await host.Client.TestConnectionAsync(host.DeviceTarget, limit.Token);

		// Assert
		Assert.True(probe.Connected, probe.Error);
		Assert.False(string.IsNullOrWhiteSpace(probe.Prompt));
		Assert.StartsWith("SSH-2.0-", probe.ServerVersion, StringComparison.Ordinal);
		Assert.Equal(target.HostKeyFingerprintSha256, probe.HostKeyFingerprintSha256);
		Assert.False(string.IsNullOrWhiteSpace(probe.HostKeyName));
	}

	/// <summary>
	/// Verifies Strict host-key verification against real OpenSSH: a pin that is not the server's key is refused with a
	/// <see cref="DeviceHostKeyException"/> that reports the key the server presented, and the probe reports the same as a failed connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAMismatchedPin_ThrowsDeviceHostKeyException()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target, configureSsh: ssh => ssh.HostKeyFingerprints[target.PinKey] = new string('A', 43));
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(() => host.Client.SendCommandAsync(host.DeviceTarget, "uname", cancellationToken: testToken));
		DeviceProbeResult probe = await host.Client.TestConnectionAsync(host.DeviceTarget, testToken);

		// Assert
		Assert.Equal(target.HostKeyFingerprintSha256, failure.PresentedFingerprintSha256);
		Assert.False(probe.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), probe.ErrorKind);
		Assert.Equal(target.HostKeyFingerprintSha256, probe.HostKeyFingerprintSha256);
	}

	#endregion

	#region Commands

	/// <summary>
	/// Verifies that a command runs against the real server through the whole stack and returns clean output: <c>uname</c> prints the kernel name.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_Uname_ReturnsTheKernelName()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		CommandResult result = await host.Client.SendCommandAsync(host.DeviceTarget, "uname", cancellationToken: limit.Token);

		// Assert
		Assert.Equal("Linux", result.Output.Trim());
		Assert.False(string.IsNullOrWhiteSpace(result.Prompt));
	}

	/// <summary>
	/// Verifies that cancelling the caller's token ends a long-running command on the real server promptly, and that the device is usable afterwards.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenCancelledDuringALongCommand_EndsPromptlyAndReleasesTheSlot()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		// The shell is busy (sleep), so it would not answer a graceful logout: a cancelled call skips it and closes the connection, whatever the read timeout is.
		using TargetClient host = TargetClient.Create(target, options => options.ReadTimeout = TimeSpan.FromSeconds(30));
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(2));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Client.SendCommandAsync(
			host.DeviceTarget,
			"sleep 60; echo done",
			new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(90) },
			cancellation.Token));
		TimeSpan cancelled = stopwatch.Elapsed;
		CommandResult next = await host.Client.SendCommandAsync(host.DeviceTarget, "echo again", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"The cancelled call returned after {cancelled.TotalSeconds:F1} s; the next operation finished {stopwatch.Elapsed.TotalSeconds:F1} s after the start.");
		Assert.True(cancelled < TimeSpan.FromSeconds(20), $"The cancelled call took {cancelled}.");
		Assert.Equal("again", next.Output.Trim());
	}

	/// <summary>
	/// Verifies <c>MaxBufferedOutputLength</c> against the real server: a command that prints 256 KiB without a line break (read-only, so it is safe on a bring-your-own host) fails with a
	/// <see cref="DeviceOutputLimitExceededException"/> that names the limit and none of the output, the connection is closed, and the device is usable afterwards. <c>uname</c> runs first at
	/// the same limit, so a login banner or prompt that does not fit the limit fails there and does not look like the behaviour under test.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheOutputExceedsTheLimit_FailsWithTheLimitAndReleasesTheSlot()
	{
		// Arrange
		const int LIMIT = 8_192;
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target, options => options.MaxBufferedOutputLength = LIMIT);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		CommandResult uname = await host.Client.SendCommandAsync(host.DeviceTarget, "uname", cancellationToken: limit.Token);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => host.Client.SendCommandAsync(
			host.DeviceTarget,
			"head -c 262144 /dev/zero | tr '\\0' x",
			cancellationToken: limit.Token));
		CommandResult next = await host.Client.SendCommandAsync(host.DeviceTarget, "echo again", cancellationToken: limit.Token);

		// Assert
		Assert.Equal("Linux", uname.Output.Trim());
		Assert.Equal(LIMIT, failure.Limit);
		Assert.DoesNotContain("xxxxxxxx", failure.Message, StringComparison.Ordinal);
		Assert.Equal("again", next.Output.Trim());
	}

	#endregion

	#region Parsing

	/// <summary>
	/// Verifies that a real Linux command is parsed by the template <c>linux_ip_address_show</c> of the Linux pack end to end: the interfaces of the host come back as
	/// records, keyed by the template's column names in lower case.
	/// </summary>
	/// <remarks>The engine ships no vendor templates, so the host adds the pack of the Linux driver package itself (<c>AddLinuxTemplates</c>); without it no template matches the platform and the command.</remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithParseOutput_ParsesIpAddressShowWithTheLinuxTemplate()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using TargetClient host = TargetClient.Create(target, configureBuilder: builder => builder.UseTextExtractTemplates(static templates => templates.AddLinuxTemplates()));

		// Act
		CommandResult result = await host.Client.SendCommandAsync(
			host.DeviceTarget,
			"ip address show",
			new CommandOptions { ParseOutput = true },
			TestContext.Current.CancellationToken);

		// Assert
		TestContext.Current.TestOutputHelper?.WriteLine($"ParseError='{result.ParseError}', records={result.Parsed?.Count}");
		Assert.Null(result.ParseError);
		Assert.NotNull(result.Parsed);
		Assert.Contains(result.Parsed, static record => string.Equals(record.Values["interface"], "lo", StringComparison.Ordinal));
		Assert.All(result.Parsed, static record => Assert.False(string.IsNullOrWhiteSpace(record.Values["mtu"])));
	}

	#endregion
}
