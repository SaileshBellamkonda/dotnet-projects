// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the redaction of command output (<see cref="NetTillerOptions.RedactCommandOutput"/>): off by default and then byte for byte what the device printed with no redaction run at all, and when it is on, every place where device text leaves the engine
/// is masked while the engine itself decides on the text as the device printed it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sessions own and dispose the scripted transports.")]
public sealed partial class CommandOutputRedactionTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const string SHOW = "show run";

	private const string REJECTED_LINE = "username bob secret HUNTER2VALUE";

	private const string RECORDING_REFUSAL = "NetTillerOptions.RedactCommandOutput cannot be used together with a recording of the sessions (NetTillerOptions.SessionLogDirectory, a transcript sink, or DeviceConnectionOptions.TranscriptWriter or TranscriptSink): a recording receives the device text as the device printed it. Turn one of the two off.";

	// One line for each kind of rule: a built-in rule, a rule that a package added, a pattern of the host, a stateful rule, and a line that none of them knows.
	private static readonly string[] _deviceLines = ["enable secret 5 $1$abcd$hashedvalue", "acme-badge BADGEVALUE1", "site-token SITEVALUE2", "section vault", "  entry VAULTVALUE3", "hostname r1"];

	private const string RAW = "enable secret 5 $1$abcd$hashedvalue\nacme-badge BADGEVALUE1\nsite-token SITEVALUE2\nsection vault\n  entry VAULTVALUE3\nhostname r1";

	private const string MASKED = "enable secret 5 <redacted>\nacme-badge <redacted>\nsite-token <redacted>\nsection vault\n  entry <redacted>\nhostname r1";

	private readonly List<ServiceProvider> _providers = [];

	private int _scans;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static string Normalized(string? text) => (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');

	// The rules of the container: a secret-line rule, and a stateful rule that counts how often a redaction begins a scan of it.
	private void AddRules(IConfigRulesBuilder rules) => rules
		.AddSecretLineRule(new SecretLineRule(@"^acme-badge (?<secret>\S+)"))
		.AddStatefulSecretLineRule(new StatefulSecretLineRule("probe-vault", () =>
		{
			_ = Interlocked.Increment(ref _scans);
			return new VaultScan();
		}));

	private ServiceProvider Container(bool redact, Action<NetTillerOptions>? configure = null, Action<CiscoIosScript>? device = null, Action<IServiceCollection>? before = null, Action<INetTillerBuilder>? build = null, Func<IDeviceSessionFactory, ManualTimeProvider, IDeviceSessionFactory>? wrap = null)
	{
		ManualTimeProvider time = new();
		ScriptedDeviceFarm farm = new(time)
		{
			ConfigureCisco = script =>
			{
				script.ShowOutputs[SHOW] = _deviceLines;
				script.RejectedConfig.Add(REJECTED_LINE);
				device?.Invoke(script);
			},
		};
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(time);
		services.AddSingleton(wrap?.Invoke(farm.Factory, time) ?? farm.Factory);
		before?.Invoke(services);
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(
			options =>
			{
				options.DeviceType = "cisco_ios";
				options.Username = "netops";
				options.Password = "pw";
				options.PrivilegedModeSecret = "s3cret";
				options.Port = 22;
				options.RedactCommandOutput = redact;
				options.SecretLinePatterns.Add(@"^site-token (?<secret>\S+)");
				configure?.Invoke(options);
			}).UseSshLikeProtocol();
		_ = builder.ConfigureConfigRules(AddRules);
		build?.Invoke(builder);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static INetTillerClient Client(ServiceProvider provider) => provider.GetRequiredService<INetTillerClient>();

	private static DeviceTarget Target => new(HOST);

	#region Off

	/// <summary>
	/// Verifies that by default the output of a command, of a batch, of a configuration send and of a command on a session of the caller is exactly what the device printed, and that no redaction is run: the stateful rule is never asked for a scan.
	/// </summary>
	[Fact]
	public async Task ByDefault_TheOutputIsAsTheDevicePrintedItAndNothingIsRedacted()
	{
		// Arrange
		ServiceProvider provider = Container(redact: false);
		INetTillerClient client = Client(provider);

		// Act
		CommandResult single = await client.SendCommandAsync(Target, SHOW, cancellationToken: Ct);
		IReadOnlyList<CommandResult> batch = await client.SendCommandsAsync(Target, [SHOW], cancellationToken: Ct);
		ConfigResult config = await client.SendConfigAsync(Target, ["snmp-server community public RO"], cancellationToken: Ct);
		(string Output, string Config, string Entered) session = await client.ExecuteAsync(
			Target,
			async (device, token) =>
			{
				CommandResult result = await device.SendCommandAsync(SHOW, cancellationToken: token);
				string text = await device.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = SHOW }, token);
				string entered = await device.EnterConfigModeAsync(cancellationToken: token);
				_ = await device.ExitConfigModeAsync(token);
				return (result.Output, text, entered);
			},
			Ct);

		// Assert
		Assert.False(new NetTillerOptions().RedactCommandOutput);
		Assert.Equal(RAW, Normalized(single.Output));
		Assert.Equal(RAW, Normalized(batch[0].Output));
		Assert.Contains("snmp-server community public RO", config.Output, StringComparison.Ordinal);
		Assert.Equal(RAW, Normalized(session.Output));
		Assert.Equal(RAW, Normalized(session.Config));
		Assert.Contains("Enter configuration commands", session.Entered, StringComparison.Ordinal);
		Assert.Equal(0, Volatile.Read(ref _scans));
	}

	#endregion

	#region Terminal control characters

	#endregion

	private static string NeverWrittenDirectory => Path.Combine(Path.GetTempPath(), "nettiller-redaction-never-written");

	private static Action<IServiceCollection>? RegisterSink(string way) =>
		way == "container" ? static services => services.AddSingleton<ISessionTranscriptSink>(new SilentSink()) : null;

	private static Action<INetTillerBuilder>? AddSink(string way) => way switch
	{
		"type" => static builder => builder.ConfigureObservability(static observability => observability.AddTranscriptSink<SilentSink>()),
		"instance" => static builder => builder.ConfigureObservability(static observability => observability.AddTranscriptSink(new SilentSink())),
		_ => null,
	};

	private static DeviceConnectionOptions DirectOptions(ManualTimeProvider time, TextWriter? log, ISessionTranscriptSink? sink, ConfigRedaction? redaction) => new()
	{
		Host = HOST,
		Port = 22,
		DeviceType = "cisco_ios",
		Username = "netops",
		Password = TestSessions.PASSWORD,
		TimeProvider = time,
		DriverRegistry = AllDrivers.Registry,
		Transport = TransportDescriptor.ForSshLike(),
		TranscriptWriter = log,
		TranscriptSink = sink,
		OutputRedaction = redaction,
	};

	private static ScriptedDeviceTransport Cisco(ManualTimeProvider time, Action<CiscoIosScript>? configure = null)
	{
		CiscoIosScript script = new(startPrivileged: true);
		script.ShowOutputs["show host"] = ["hostname r3"];
		configure?.Invoke(script);
		return script.Attach(time);
	}

	// A reply that stops inside a line: no line end and no prompt follow.
	private static void AnswerPartially(ScriptedDeviceTransport transport) =>
		_ = transport.OnRegex("^show part", static _ => [new ScriptChunk("show part\r\nhostname r1\r\ntoken-value PARTIAL4")]);

	private static async Task<DeviceSession> RedactedSessionAsync(ManualTimeProvider time, ScriptedDeviceTransport transport, ConfigRedaction redaction)
	{
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, time);
		session.RedactOutputWith(redaction);
		return session;
	}

	private static ConfigRedaction Throwing() => new(statefulRules: [new StatefulSecretLineRule("probe-throws", static () => new ThrowingScan())]);

	private static void AssertAllMasked(string text)
	{
		string[] lines = [.. Normalized(text).Split('\n').Where(static line => line.Trim().Length > 0)];
		Assert.NotEmpty(lines);
		Assert.All(lines, static line => Assert.Equal("<redacted>", line.Trim()));
	}

	private static SessionContext NewContext(ScriptedDeviceTransport transport, ManualTimeProvider time)
	{
		DeviceConnectionOptions options = TestSessions.Options("cisco_ios", time);
		return new SessionContext(transport, options, AllDrivers.Registry.Resolve("cisco_ios").Platform, new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());
	}
}
