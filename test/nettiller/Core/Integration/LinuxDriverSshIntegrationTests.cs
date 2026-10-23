// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Docker-tier integration tests that run the <c>linux</c> driver through the whole stack (DI, client, lease coordinator, session factory,
/// SSH transport, session engine) against a real OpenSSH server.
/// </summary>
/// <remarks>
/// The server comes from the shared <see cref="SshTargetFixture"/> (a bring-your-own host of <c>NETTILLER_IT_HOST</c>, else a throwaway Testcontainers
/// OpenSSH container on the Docker engine that answers, else the tests skip with a reason; a container that cannot be started on an engine that answers fails them), see <see cref="IntegrationEnvironment"/>.
/// The tests that change the server (<c>sudo</c> elevation) run against a bring-your-own host only with <c>NETTILLER_IT_ALLOW_WRITES=1</c>; the jump host
/// test always runs against a container of its own. They use the system clock and real sockets, and are tagged <c>Category=Docker</c> so that
/// <c>--filter-not-trait "Category=Docker"</c> leaves them out.
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
/// <param name="bastion">The bastion of the jump host test.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LinuxDriverSshIntegrationTests(SshTargetFixture fixture, BastionFixture bastion) : IDisposable
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private INetTillerClient CreateClient(SshTarget target, Action<NetTillerOptions>? configure = null, Action<SshOptions>? configureSsh = null)
	{
		ServiceProvider provider = IntegrationEnvironment.CreateProvider(target, configure, configureSsh);
		_providers.Add(provider);
		return provider.GetRequiredService<INetTillerClient>();
	}

	#region Privilege escalation

	/// <summary>
	/// Verifies that the client becomes root through <c>sudo -s</c> on every connection, ten times in a row (each on a new connection),
	/// so a first sudo that prints the sudo lecture and the timing of the password request are both covered.
	/// </summary>
	/// <remarks>The container has <c>SUDO_ACCESS=true</c> and its password is the sudo password; a bring-your-own host needs <c>NETTILLER_IT_SECRET</c> and <c>NETTILLER_IT_ALLOW_WRITES=1</c>.</remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithASudoSecret_ElevatesOnEveryConnection()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		if (target.Secret is null)
		{
			Assert.Skip("The target has no sudo secret (set NETTILLER_IT_SECRET for a bring-your-own host).");
		}

		INetTillerClient client = CreateClient(target, o => o.PrivilegedModeSecret = target.Secret);

		// Act and Assert
		for (int run = 1; run <= 10; run++)
		{
			CommandResult result = await client.SendCommandAsync(target.ToDeviceTarget(), "id -u", cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(string.Equals("0", result.Output.Trim(), StringComparison.Ordinal), $"Run {run} was not root.");
		}
	}

	#endregion

	#region Commands

	/// <summary>
	/// Verifies that a command runs on the real server through the full stack and returns clean output.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_RunsAndReturnsTheOutput()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target);

		// Act
		CommandResult result = await client.SendCommandAsync(target.ToDeviceTarget(), "echo nettiller-it-$((40+2))", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("nettiller-it-42", result.Output.Trim());
		Assert.False(string.IsNullOrWhiteSpace(result.Prompt));
	}

	/// <summary>
	/// Verifies that several commands run in order over one connection.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandsAsync_RunsAllCommandsInOrder()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target);

		// Act
		IReadOnlyList<CommandResult> results = await client.SendCommandsAsync(target.ToDeviceTarget(), ["echo first", "echo second", "echo third"], cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["first", "second", "third"], results.Select(static r => r.Output.Trim()));
	}

	/// <summary>
	/// Verifies the read model under load: a large output arrives complete and in order (the buffer of the SSH library is drained as data arrives).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAVeryLargeOutput_ArrivesCompleteAndInOrder()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target, o => o.ReadTimeout = TimeSpan.FromSeconds(60));
		const int LINES = 200_000;

		// Act
		CommandResult result = await client.SendCommandAsync(target.ToDeviceTarget(), $"seq 1 {LINES}", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(60) }, TestContext.Current.CancellationToken);

		// Assert
		string[] lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		Assert.Equal(LINES, lines.Length);
		for (int index = 0; index < lines.Length; index++)
		{
			Assert.Equal((index + 1).ToString(CultureInfo.InvariantCulture), lines[index]);
		}
	}

	/// <summary>
	/// Verifies that the pseudo-terminal is the documented default terminal: 511 columns by 1000 rows, identified as vt100.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_ReportsTheDefaultTerminal()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target);

		// Act
		CommandResult result = await client.SendCommandAsync(target.ToDeviceTarget(), "echo $TERM $(stty size)", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("vt100 1000 511", result.Output.Trim());
	}

	/// <summary>
	/// Verifies that cancelling the caller's token ends a long-running command promptly.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenCancelled_EndsPromptly()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancellation.CancelAfter(TimeSpan.FromSeconds(2));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		Task<CommandResult> call = client.SendCommandAsync(target.ToDeviceTarget(), "sleep 60; echo done", new CommandOptions { ReadTimeout = TimeSpan.FromSeconds(90) }, cancellation.Token);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"Cancellation took {stopwatch.Elapsed}.");
	}

	#endregion

	#region Connection behaviour

	/// <summary>
	/// Verifies the connection probe: the prompt, the server version, and the host key are reported, and the key is the one that was pinned.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task TestConnectionAsync_ReportsPromptServerVersionAndHostKey()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target);

		// Act
		DeviceProbeResult result = await client.TestConnectionAsync(target.ToDeviceTarget(), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.Connected, result.Error);
		Assert.False(string.IsNullOrWhiteSpace(result.Prompt));
		Assert.StartsWith("SSH-2.0-", result.ServerVersion, StringComparison.Ordinal);
		Assert.False(string.IsNullOrWhiteSpace(result.HostKeyName));
		Assert.Equal(43, result.HostKeyFingerprintSha256?.Length);
		Assert.Equal(target.HostKeyFingerprintSha256, result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies Strict host-key verification end to end: the server's fingerprint (pinned by the host name, written with the <c>SHA256:</c> prefix and padding) is accepted, another one
	/// is rejected with the real one reported.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StrictHostKeyVerification_AcceptsTheRealFingerprintAndRejectsAnother()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		string fingerprint = target.HostKeyFingerprintSha256;
		INetTillerClient strict = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.PinHost(ssh, target, "SHA256:" + fingerprint + "="));
		INetTillerClient wrong = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.PinHost(ssh, target, new string('A', 43)));

		// Act
		CommandResult accepted = await strict.SendCommandAsync(target.ToDeviceTarget(), "echo strict-ok", cancellationToken: TestContext.Current.CancellationToken);
		DeviceProbeResult rejected = await wrong.TestConnectionAsync(target.ToDeviceTarget(), TestContext.Current.CancellationToken);
		DeviceHostKeyException failure = await Assert.ThrowsAsync<DeviceHostKeyException>(() => wrong.SendCommandAsync(target.ToDeviceTarget(), "echo never", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("strict-ok", accepted.Output.Trim());
		Assert.False(rejected.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), rejected.ErrorKind);
		Assert.Equal(fingerprint, rejected.HostKeyFingerprintSha256);
		Assert.Equal(fingerprint, failure.PresentedFingerprintSha256);
		Assert.Contains(fingerprint, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that refused credentials surface as an authentication failure whose message carries no secret.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithAWrongPassword_ThrowsDeviceAuthenticationException()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target, o => o.Password = "definitely-the-wrong-password");

		// Act
		DeviceAuthenticationException exception = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.SendCommandAsync(target.ToDeviceTarget(), "echo never", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.DoesNotContain("definitely-the-wrong-password", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unreachable port is reported as a connection failure (refused or timed out) within the connection timeout, and not as a host-key failure: the port is pinned,
	/// so the failure can only come from the connection attempt.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_ToAClosedPort_FailsWithAConnectionErrorWithinTheTimeout()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(
			target,
			o => o.ConnectionTimeout = TimeSpan.FromSeconds(3),
			ssh => ssh.HostKeyFingerprints[string.Create(CultureInfo.InvariantCulture, $"{target.Host}:1")] = target.HostKeyFingerprintSha256);
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		DeviceConnectionException exception = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => client.SendCommandAsync(new DeviceTarget(target.Host, 1, "linux"), "echo never", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.IsNotType<DeviceHostKeyException>(exception);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"The failure took {stopwatch.Elapsed}.");
	}

	/// <summary>
	/// Verifies remote-close handling: after the shell exits, the pending read fails promptly (not after the read timeout) and the session reports it is no longer alive.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ExecuteAsync_WhenTheRemoteShellExits_TheReadFailsPromptlyAndTheSessionIsNotAlive()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		INetTillerClient client = CreateClient(target, o => o.ReadTimeout = TimeSpan.FromSeconds(60));
		Stopwatch stopwatch = new();

		// Act
		bool alive = await client.ExecuteAsync(
			target.ToDeviceTarget(),
			async (session, token) =>
			{
				await session.WriteAsync("exit\n", token);
				stopwatch.Start();
				await Assert.ThrowsAsync<DeviceReadException>(() => session.ReadUntilPatternAsync("this-never-matches", TimeSpan.FromSeconds(60), cancellationToken: token));
				stopwatch.Stop();
				return session.IsAlive;
			},
			TestContext.Current.CancellationToken);

		// Assert
		Assert.False(alive);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"Noticing the close took {stopwatch.Elapsed}.");
	}

	/// <summary>
	/// Verifies that a jump host tunnels the connection: the device is reached through a bastion, and the bastion's and the device's host keys are pinned and verified separately.
	/// </summary>
	/// <remarks>Runs against the container of the <see cref="BastionFixture"/> only: TCP forwarding has to be switched on in its <c>sshd</c>, which a bring-your-own host never is.</remarks>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_ThroughAJumpHost_ReachesTheDevice()
	{
		// Arrange
		SshTarget target = await bastion.RequireAsync();
		INetTillerClient client = CreateClient(target, configureSsh: ssh => IntegrationEnvironment.UseJumpHost(ssh, target));

		// Act
		CommandResult result = await client.SendCommandAsync(IntegrationEnvironment.JumpTarget, "echo through-the-bastion", cancellationToken: TestContext.Current.CancellationToken);
		DeviceProbeResult probe = await client.TestConnectionAsync(IntegrationEnvironment.JumpTarget, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("through-the-bastion", result.Output.Trim());
		Assert.True(probe.Connected, probe.Error);
	}

	[GeneratedRegex(@"^\d{8}T\d{6}Z-[0-9a-f]{32}-1\.ndjson$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TranscriptFileName();

	/// <summary>
	/// Verifies that the session log file is written, named from the time and the identifier of the session (it holds no device name), and contains no password.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithASessionLogDirectory_WritesATranscriptWithoutTheSecret()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		string directory = Path.Combine(Path.GetTempPath(), $"nettiller-it-logs-{Guid.NewGuid():N}");
		INetTillerClient client = CreateClient(target, o => o.SessionLogDirectory = directory);
		try
		{
			// Act
			await client.SendCommandAsync(new DeviceTarget(target.Host, target.Port, "linux", "it-device"), "echo transcript-marker", cancellationToken: TestContext.Current.CancellationToken);

			// Assert
			string file = Assert.Single(Directory.GetFiles(directory));
			Assert.Matches(TranscriptFileName(), Path.GetFileName(file));
			Assert.DoesNotContain("it-device", Path.GetFileName(file), StringComparison.Ordinal);
			string transcript = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
			Assert.Contains("transcript-marker", transcript, StringComparison.Ordinal);
			Assert.DoesNotContain(target.Password, transcript, StringComparison.Ordinal);
		}
		finally
		{
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, recursive: true);
			}
		}
	}

	#endregion
}
