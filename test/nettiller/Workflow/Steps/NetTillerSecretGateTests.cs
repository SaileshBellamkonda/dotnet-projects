// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;

using GoldBull.NetTiller.Protocol.Ssh;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// The secrets gate: for every kind of secret that a credential domain holds, including the three of the jump host, a device (or the library) that echoes the secret back must not get it into an
/// exception text, a log line, or any field of a result.
/// </summary>
/// <remarks>
/// <para>
/// The single-step steps (a command, a probe, a snapshot) are built the way a host does (<c>AddNetTiller</c> and <c>UseSshProtocol</c> for a keyed credential domain, then the steps for the same key), so that
/// the jump host reaches the scrubber through the real options of the SSH package. The steps that need one session for several steps (a sequence of commands, a configuration push) are built by hand
/// over the same options, because a fake client cannot open a session. A fake client stands in for the wire and, on every path that returns or raises text, includes the secret as a device would when it echoes a
/// credential. The surfaces that are searched are the reason and details of every raised failure, the whole text of every log entry including its exception, and the JSON of every result (which holds every
/// public member, so a field added later is searched too).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerSecretGateTests
{
	private const string KEY = "gate";
	private const string DEVICE_PASSWORD = "Dev1ce-Passw0rd-Alpha";
	private const string ENABLE_SECRET = "Enabl3-Secret-Bravo";
	private const string KEY_LINE = "b3BlbnNzaC1rZXktdjEAAAAABG5vbmUAAAAEbm9uZQAAAAAAAAABAAAAMwAAAAtzc2gtZWQyNTUxOQ";
	private const string PRIVATE_KEY = "-----BEGIN OPENSSH PRIVATE KEY-----\n" + KEY_LINE + "\n-----END OPENSSH PRIVATE KEY-----";
	private const string KEY_PASSPHRASE = "Passphr4se-Charlie";
	private const string JUMP_PASSWORD = "Jump-Passw0rd-Delta";
	private const string JUMP_KEY_LINE = "c2VjcmV0LWp1bXAta2V5LW1hdGVyaWFsLWVjaG8tZm94dHJvdC1nb2xm";
	private const string JUMP_PRIVATE_KEY = "-----BEGIN OPENSSH PRIVATE KEY-----\n" + JUMP_KEY_LINE + "\n-----END OPENSSH PRIVATE KEY-----";
	private const string JUMP_PASSPHRASE = "Jump-Passphr4se-Hotel";

	private static readonly JsonSerializerOptions _json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Gets every kind of secret with the text to search for: the secret itself, or a body line of a key.</summary>
	public static TheoryData<string, string> Secrets => new()
	{
		{ "device password", DEVICE_PASSWORD },
		{ "enable secret", ENABLE_SECRET },
		{ "private key", KEY_LINE },
		{ "key passphrase", KEY_PASSPHRASE },
		{ "jump host password", JUMP_PASSWORD },
		{ "jump host private key", JUMP_KEY_LINE },
		{ "jump host key passphrase", JUMP_PASSPHRASE },
	};

	private static void ConfigureCore(NetTillerOptions o)
	{
		o.Host = "sw01.example.net";
		o.DeviceType = "cisco_ios";
		o.Username = "netops";
		o.Password = DEVICE_PASSWORD;
		o.PrivilegedModeSecret = ENABLE_SECRET;
		o.PrivateKey = PRIVATE_KEY;
		o.PrivateKeyPassphrase = KEY_PASSPHRASE;
		o.RedactConfigSecrets = false;
	}

	private static void ConfigureSsh(SshOptions o, bool withJumpHost)
	{
		o.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny;
		if (withJumpHost)
		{
			o.JumpHost = new SshJumpHostOptions
			{
				Host = "jump.example.net",
				Username = "jumper",
				Password = JUMP_PASSWORD,
				PrivateKey = JUMP_PRIVATE_KEY,
				PrivateKeyPassphrase = JUMP_PASSPHRASE,
			};
		}
	}

	// The steps of a host: the real registration for the credential domain, with a fake client under its key.
	private static ServiceProvider Build(CapturingLogger capture, FakeNetTillerClient client, bool withJumpHost = true)
	{
		ServiceCollection services = new();
		services.AddKeyedSingleton<INetTillerClient>(KEY, client);
		services.AddSingleton<ILoggerFactory>(_ => new CapturingLoggerFactory(capture));
		services.AddNetTillerWithDefaultDrivers(ConfigureCore, KEY).UseSshProtocol(o => ConfigureSsh(o, withJumpHost));
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps(KEY));
		return services.BuildServiceProvider();
	}

	// The steps that need a session for several steps, over the same options, with a runner that works over the fake client.
	private static (NetTillerCommandSteps Commands, NetTillerConfigSteps Configs) BuildByHand(CapturingLogger capture, FakeNetTillerClient client)
	{
		NetTillerOptions core = new();
		ConfigureCore(core);
		client.SnapshotOptions = core;

		// The contributors are those of the real SSH registration of the domain. The executor asks them once, when it is created, so the container needs to live only as long as this method.
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(ConfigureCore, KEY).UseSshProtocol(o => ConfigureSsh(o, withJumpHost: true));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISecretsContributor[] contributors = [.. provider.GetKeyedServices<ISecretsContributor>(KEY)];
		NetTillerStepExecutor executor = TestHarness.Executor(coreOptions: core, secretsContributors: contributors, logger: capture.CreateLogger("GoldBull.NetTiller.Workflow.Steps"));
		ClientDeviceRunner runner = new(client);
		return (new NetTillerCommandSteps(client, runner, executor, parser: null), new NetTillerConfigSteps(client, runner, executor));
	}

	// A client that echoes the text on every path that returns or raises text, as a device that prints a credential would.
	private static FakeNetTillerClient Echoing(string echo, Func<Exception>? commandFailure = null) => new()
	{
		OnSendCommand = (_, command, _) => commandFailure is null
			? Task.FromResult(new CommandResult { Command = command, Output = $"login: {echo} accepted", Prompt = $"{echo}#" })
			: throw commandFailure(),
		OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = $"% Invalid input near {echo}", ErrorDetected = true, ErrorLine = $"set {echo}" }),
		OnGetConfig = (_, _) => Task.FromResult($"hostname r1\nbanner {echo}\nend"),
		OnTestConnection = _ => Task.FromResult(new DeviceProbeResult { Connected = false, Host = "sw01.example.net", ErrorKind = nameof(DeviceAuthenticationException), Error = $"refused {echo}" }),
	};

	private static string Json(object result) => JsonSerializer.Serialize(result, result.GetType(), _json);

	private static string TextOf(StepFailureException failure) => $"{failure.Message}\n{failure.FailureDetails?.ErrorType}\n{failure}";

	/// <summary>
	/// Verifies, for every kind of secret, that nothing the steps return carries it: the output and prompt of a command, the batch, the probe, the configuration snapshot and the result of
	/// a rejected push, with the secret echoed by the device in each of them.
	/// </summary>
	/// <param name="kind">The kind of secret, for the report.</param>
	/// <param name="secret">The text to search for.</param>
	[Theory]
	[MemberData(nameof(Secrets))]
	public async Task Results_NeverCarryTheSecret(string kind, string secret)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(kind);
		CapturingLogger capture = new();
		FakeNetTillerClient client = Echoing(secret);
		await using ServiceProvider provider = Build(capture, client);
		INetTillerCommandSteps commands = provider.GetRequiredKeyedService<INetTillerCommandSteps>(KEY);
		INetTillerConfigSteps configs = provider.GetRequiredKeyedService<INetTillerConfigSteps>(KEY);
		(NetTillerCommandSteps byHandCommands, NetTillerConfigSteps byHandConfigs) = BuildByHand(capture, Echoing(secret));

		// Act
		DeviceCommandResultV2 command = await commands.SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceProbeResultV2 probe = await commands.TestConnectionV2Async(new DeviceProbeRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceConfigSnapshotV2 snapshot = await configs.GetConfigV2Async(new DeviceGetConfigRequestV2(), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandBatchResultV2 batch = await byHandCommands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(["show version"]), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceConfigResultV2 pushed = await byHandConfigs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname r1"]), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert: the replacement mark in the text shows that the device did echo the secret there, and that nothing of it came out.
		foreach (object result in (object[])[command, batch, probe, snapshot, pushed])
		{
			Assert.DoesNotContain(secret, Json(result), StringComparison.Ordinal);
		}

		Assert.DoesNotContain(secret, capture.AllText, StringComparison.Ordinal);
		Assert.Contains(SecretScrubber.REPLACEMENT, command.Output, StringComparison.Ordinal);
		Assert.Contains(SecretScrubber.REPLACEMENT, snapshot.Text, StringComparison.Ordinal);
		Assert.Contains(SecretScrubber.REPLACEMENT, Assert.Single(batch.Results).Output, StringComparison.Ordinal);
		Assert.Contains(SecretScrubber.REPLACEMENT, pushed.Output, StringComparison.Ordinal);
		Assert.Contains(SecretScrubber.REPLACEMENT, probe.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, for every kind of secret, that no failure the steps raise carries it: a failure of the library whose message quotes the secret, a rejected push that is raised, and a defect of the
	/// runtime whose message quotes it (which is also logged whole, with its exception, at Error).
	/// </summary>
	/// <param name="kind">The kind of secret, for the report.</param>
	/// <param name="secret">The text to search for.</param>
	[Theory]
	[MemberData(nameof(Secrets))]
	public async Task Failures_NeverCarryTheSecret_InTheReasonTheDetailsOrTheLog(string kind, string secret)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(kind);
		CapturingLogger capture = new();
		int call = 0;
		FakeNetTillerClient client = Echoing(
			secret,
			() => ++call == 1
				? new DeviceBusyException($"All sessions are in use; the device printed {secret}.", new IOException($"inner {secret}"))
				: new InvalidOperationException($"defect while handling {secret}", new FormatException($"inner {secret}")));
		await using ServiceProvider provider = Build(capture, client);
		INetTillerCommandSteps commands = provider.GetRequiredKeyedService<INetTillerCommandSteps>(KEY);
		(_, NetTillerConfigSteps byHandConfigs) = BuildByHand(capture, Echoing(secret));

		// Act
		StepFailureException library = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException defect = await Assert.ThrowsAsync<StepFailureException>(() => commands.SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException rejected = await Assert.ThrowsAsync<StepFailureException>(() => byHandConfigs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname r1"]) { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, ParseCode(library));
		Assert.Equal(DeviceErrorCodes.UNKNOWN_AFTER_CHANGE, ParseCode(defect));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, ParseCode(rejected));
		foreach (StepFailureException failure in (StepFailureException[])[library, defect, rejected])
		{
			Assert.DoesNotContain(secret, TextOf(failure), StringComparison.Ordinal);
		}

		Assert.DoesNotContain(secret, capture.AllText, StringComparison.Ordinal);
		Assert.Contains(capture.Entries, static entry => entry.Level == LogLevel.Error && entry.Exception is not null);
	}

	private static string? ParseCode(Exception failure) => NetTillerFailure.TryGetCode(failure, out string? code) ? code : null;

	/// <summary>
	/// Verifies that the jump host secrets are scrubbed only because the steps read them from the secrets contributor that the SSH protocol registers for the domain: without a jump host in the SSH options the same echo is not a secret the
	/// layer knows, and the device secrets are still scrubbed. This keeps the tests above from passing for the wrong reason.
	/// </summary>
	[Fact]
	public async Task WithoutAJumpHostInTheSshOptions_OnlyTheDeviceSecretsAreKnown()
	{
		// Arrange
		CapturingLogger capture = new();
		FakeNetTillerClient client = Echoing(JUMP_PASSWORD);
		FakeNetTillerClient deviceClient = Echoing(DEVICE_PASSWORD);
		await using ServiceProvider provider = Build(capture, client, withJumpHost: false);
		await using ServiceProvider deviceProvider = Build(capture, deviceClient, withJumpHost: false);

		// Act
		DeviceCommandResultV2 jump = await provider.GetRequiredKeyedService<INetTillerCommandSteps>(KEY).SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		DeviceCommandResultV2 device = await deviceProvider.GetRequiredKeyedService<INetTillerCommandSteps>(KEY).SendCommandV2Async(new DeviceCommandRequestV2("show version"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Contains(JUMP_PASSWORD, jump.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(DEVICE_PASSWORD, device.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the scrubber on its own for every secret of the domain: the options of the device and the secrets of the contributors (those of the jump host) are all known, a domain without a
	/// contributor, or with one that supplies no secret, adds none.
	/// </summary>
	[Fact]
	public void FromCredentialDomain_KnowsTheSecretsOfTheDeviceAndOfTheContributors()
	{
		// Arrange
		NetTillerOptions core = new() { Password = DEVICE_PASSWORD, PrivilegedModeSecret = ENABLE_SECRET, PrivateKey = PRIVATE_KEY, PrivateKeyPassphrase = KEY_PASSPHRASE };
		FixedSecretsContributor jumpHost = new(JUMP_PASSWORD, JUMP_PRIVATE_KEY, JUMP_PASSPHRASE);
		string text = string.Join(' ', DEVICE_PASSWORD, ENABLE_SECRET, KEY_LINE, KEY_PASSPHRASE, JUMP_PASSWORD, JUMP_KEY_LINE, JUMP_PASSPHRASE);

		// Act
		string withJump = SecretScrubber.FromCredentialDomain(core, [jumpHost]).Scrub(text);
		string withoutJump = SecretScrubber.FromCredentialDomain(core, [new FixedSecretsContributor()]).Scrub(text);
		string withoutSsh = SecretScrubber.FromCredentialDomain(core, null).Scrub(text);

		// Assert
		Assert.Equal(string.Join(' ', Enumerable.Repeat(SecretScrubber.REPLACEMENT, 7)), withJump);
		Assert.Equal(string.Join(' ', SecretScrubber.REPLACEMENT, SecretScrubber.REPLACEMENT, SecretScrubber.REPLACEMENT, SecretScrubber.REPLACEMENT, JUMP_PASSWORD, JUMP_KEY_LINE, JUMP_PASSPHRASE), withoutJump);
		Assert.Equal(withoutJump, withoutSsh);
	}
}
