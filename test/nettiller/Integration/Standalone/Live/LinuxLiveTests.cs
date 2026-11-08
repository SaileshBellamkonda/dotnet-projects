// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The first class of the Core-only live tier: the whole life of a session against a real Linux <c>sshd</c> (the Testcontainers OpenSSH container, or a bring-your-own host), through the public API only.
/// Connect, run a command, enter and leave configuration mode (on a Linux host that is privilege elevation with <c>sudo -s</c>), close, and connect again.
/// </summary>
/// <remarks>
/// This class needs nothing but <c>NetTiller.Core</c>: no Durable Task and no lab (the router classes of the tier deploy theirs through <c>ContainerLab</c>). Like every other Docker-tier class it skips with a reason when no Docker engine answers and fails when an engine answers but the
/// container cannot be started (<see cref="SshTargetFixture"/>). The tests that elevate change the target in the sense of the fixture's contract, so against a bring-your-own host they need
/// <c>NETTILLER_IT_ALLOW_WRITES=1</c> and <c>NETTILLER_IT_SECRET</c>.
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxLiveTests(SshTargetFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>
	/// Verifies a session of the whole life against a real sshd: connect, a command, a second command on the same session, close, and a second session afterwards (the connection
	/// slot and the server's connection limit are free again).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Session_ConnectCommandClose_AndConnectAgain()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using LiveClient live = LiveClient.Create(target);
		LiveNode node = live.Node;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		string first;
		string second;
		DeviceSession session = await live.Factory.ConnectAsync(node.Connection, limit.Token);
		await using (session)
		{
			first = (await session.SendCommandAsync("uname", null, limit.Token)).Output.Trim();
			second = (await session.SendCommandAsync("echo live-tier", null, limit.Token)).Output.Trim();
		}

		DeviceSession again = await live.Factory.ConnectAsync(node.Connection, limit.Token);
		await using (again)
		{
			_ = await again.SendCommandAsync("true", null, limit.Token);
		}

		// Assert
		Assert.Equal("Linux", first);
		Assert.Equal("live-tier", second);
	}

	/// <summary>
	/// Verifies configuration mode on a real Linux host: with the sudo secret the driver enters it (a root shell, seen from the user id the shell reports) and leaves it (the login user again), on the same session,
	/// and the session is still usable afterwards. A host without a secret has no configuration mode and the test skips.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Session_EnterAndExitConfigMode_ChangesTheUserAndBack()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		if (target.Secret is null)
		{
			Assert.Skip("The target has no sudo secret (set NETTILLER_IT_SECRET for a bring-your-own host), so a Linux session has no configuration mode.");
		}

		using LiveClient live = LiveClient.Create(target, withSecret: true);
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceSession session = await live.Factory.ConnectAsync(live.Node.Connection, limit.Token);
		await using (session)
		{
			string before = (await session.SendCommandAsync("id -u", null, limit.Token)).Output.Trim();
			_ = await session.EnterConfigModeAsync(null, limit.Token);
			string inside = (await session.SendCommandAsync("id -u", null, limit.Token)).Output.Trim();
			_ = await session.ExitConfigModeAsync(limit.Token);
			string after = (await session.SendCommandAsync("id -u", null, limit.Token)).Output.Trim();

			// Assert
			Assert.NotEqual("0", before);
			Assert.Equal("0", inside);
			Assert.Equal(before, after);
		}
	}

	/// <summary>
	/// Verifies the public client the way a consumer calls it: a probe, then a command through <see cref="INetTillerClient.SendCommandAsync"/> (which connects, runs and closes on its own).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Client_ProbeThenSendCommand_ReportsThePromptAndTheOutput()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using LiveClient live = LiveClient.Create(target);
		DeviceTarget deviceTarget = target.ToDeviceTarget();
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceProbeResult probe = await live.Client.TestConnectionAsync(deviceTarget, limit.Token);
		CommandResult result = await live.Client.SendCommandAsync(deviceTarget, "uname", cancellationToken: limit.Token);

		// Assert
		Assert.True(probe.Connected, probe.Error);
		Assert.Equal(target.HostKeyFingerprintSha256, probe.HostKeyFingerprintSha256);
		Assert.Equal("Linux", result.Output.Trim());
		Assert.False(string.IsNullOrWhiteSpace(result.Prompt));
	}

	/// <summary>
	/// Records the fixture of the Linux platform when the record switch is on: the scenario of the platform runs on the real sshd through the recording decorator, and the scrubbed transcript and the results of the run are written to the directory that
	/// <c>NETTILLER_IT_RECORD</c> names, after the replay of the transcript has given the same results. Without the switch the test skips and writes nothing.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Record_TheScrubbedFixture_WhenTheRecordSwitchIsOn()
	{
		// Arrange
		string directory = FixtureRecorder.RequireSwitch();
		SshTarget target = await fixture.RequireAsync();
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		string transcript = await FixtureRecorder.RecordAsync(RecordedPlatforms.Linux, target, directory, limit.Token);

		// Assert
		Assert.True(File.Exists(transcript));
	}
}
