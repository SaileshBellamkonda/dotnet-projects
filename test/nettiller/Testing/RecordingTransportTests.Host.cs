// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Ssh;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The tests of the recording transport that run over a container: the verb that puts the recorder in front of the transport of a credential domain, in every order of the verb and the protocol, and what a session over it leaves in the recordings folder.
/// </summary>
public sealed partial class RecordingTransportTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private const string LOGIN_PASSWORD = "login-p4ssword";

	private const string ENABLE_SECRET = "enable-s3cret-value";

	private const string TARGET_PASSWORD = "target-only-pass";

	private const string CONTRIBUTED_SECRET = "jump-host-pass-1";

	private const string OPTIONS_KEY = "options-key-literal";

	private const string OPTIONS_PASSPHRASE = "options-passphrase-1";

	private const string TARGET_KEY = "target-key-literal";

	private const string TARGET_PASSPHRASE = "target-passphrase-1";

	private const string NO_DIRECTORY = "The recording has no directory to write to: set SessionLogDirectory for the credential domain.";

	private readonly List<ServiceProvider> _providers = [];

	private string RecordingsDirectory => Path.Combine(_directory, "recordings");

	private static DeviceTarget TransportOnlyTarget(DeviceCredentials? credentials = null) => new(Hosts.DEVICE_HOST, DeviceType: Hosts.TRANSPORT_ONLY, Credentials: credentials);

	private void DisposeProviders()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	private Action<NetTillerOptions> Options(bool withDirectory = true, bool withKey = true) => options =>
	{
		options.Username = "netops";
		options.Password = LOGIN_PASSWORD;
		options.PrivilegedModeSecret = ENABLE_SECRET;
		options.PrivateKey = withKey ? OPTIONS_KEY : null;
		options.PrivateKeyPassphrase = withKey ? OPTIONS_PASSPHRASE : null;
		options.SessionLogDirectory = withDirectory ? _directory : null;
	};

	private ServiceProvider BuildHost(ManualTimeProvider time, Func<INetTillerBuilder, INetTillerBuilder> compose, bool withDirectory = true)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = compose(services.AddHost(Options(withDirectory)));
		return Build(services);
	}

	private async Task<string[]> RecordingTextsAsync()
	{
		if (!Directory.Exists(RecordingsDirectory))
		{
			return [];
		}

		string[] files = Directory.GetFiles(RecordingsDirectory, "*.ndjson");
		string[] texts = new string[files.Length];
		for (int index = 0; index < files.Length; index++)
		{
			texts[index] = await File.ReadAllTextAsync(files[index], Ct);
		}

		return texts;
	}

	private const string OUTPUT_REDACTED = "NetTillerOptions.RedactCommandOutput cannot be used together with the recording that AddRecording writes under NetTillerOptions.SessionLogDirectory: a recording receives the device text as the device printed it. Turn one of the two off.";

	private ServiceProvider BuildRedactingHost(ManualTimeProvider time, ScriptedDeviceFactory device, bool withDirectory)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(Options(withDirectory)).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording());
		_ = services.Configure<NetTillerOptions>(static options => options.RedactCommandOutput = true);
		return Build(services);
	}

	/// <summary>
	/// Verifies that a domain that redacts its command output and records to a directory gets no client.
	/// </summary>
	[Fact]
	public void AddRecording_OfADomainThatRedactsItsOutput_RefusesTheClient()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildRedactingHost(time, device, withDirectory: true);

		// Act
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.Contains(refused.Failures, static failure => failure.Contains("NetTillerOptions.RedactCommandOutput", StringComparison.Ordinal));
		Assert.Empty(device.Requests);
	}

	/// <summary>
	/// Verifies that the recording refuses the connection of a client that redacts its output when the options were changed after it was made, the switch off and a directory set, and records nothing.
	/// </summary>
	[Fact]
	public async Task AddRecording_WithTheSwitchOffAndADirectorySetAfterTheClientWasMade_RefusesTheConnection()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildRedactingHost(time, device, withDirectory: false);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		NetTillerOptions live = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		live.RedactCommandOutput = false;
		live.SessionLogDirectory = _directory;

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await client.SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct));
		string[] recordings = await RecordingTextsAsync();

		// Assert
		Assert.Equal(OUTPUT_REDACTED, refused.Message);
		Assert.Empty(device.Requests);
		Assert.Empty(recordings);
	}

	/// <summary>
	/// Verifies that a session over a protocol that the decorator was put in front of is recorded, whichever came first, the verb or the protocol (also when a protocol selected before the decorator was replaced after it): the recording is one file in the
	/// recordings folder whose entries are the conversation of the session, the session itself gets its real output, and the factory of the protocol was reached under the name of its own key.
	/// </summary>
	/// <param name="order">The order of the calls: <c>before</c> (the decorator, then the protocol), <c>after</c> (the protocol, then the decorator) or <c>replaced</c> (a protocol, the decorator, another protocol).</param>
	[Theory]
	[InlineData("before")]
	[InlineData("after")]
	[InlineData("replaced")]
	public async Task AddRecording_WhateverTheOrderOfTheProtocol_RecordsTheSession(string order)
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		TransportDescriptor ssh = TransportDescriptor.ForSshLike();
		ServiceProvider provider = BuildHost(time, host => order switch
		{
			"before" => host.ConfigureDecorators(static decorators => decorators.AddRecording()).UseCustomProtocol(Hosts.TEST_OWNER, ssh, device),
			"after" => host.UseCustomProtocol(Hosts.TEST_OWNER, ssh, device).ConfigureDecorators(static decorators => decorators.AddRecording()),
			_ => host.UseReplayProtocol().ConfigureDecorators(static decorators => decorators.AddRecording()).UseCustomProtocol(Hosts.TEST_OWNER, ssh, device),
		});

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] recordings = await RecordingTextsAsync();

		// Assert
		Assert.Contains("Acme OS 1.0", result.Output, StringComparison.Ordinal);
		Assert.Single(device.Requests);
		string text = Assert.Single(recordings);
		Assert.Contains("show version", text, StringComparison.Ordinal);
		Assert.Contains("Acme OS 1.0", text, StringComparison.Ordinal);
		Assert.Same(device, Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
	}

	/// <summary>
	/// Verifies that the recording is a transcript that the reader reads back: the conversation of the session in order, a write that holds the command, the device output that holds its reply, and the close.
	/// </summary>
	[Fact]
	public async Task AddRecording_Recording_IsReadBackByTheReader()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()));

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		SessionRecording recording = await TranscriptReader.ReadFilesAsync(Directory.GetFiles(RecordingsDirectory, "*.ndjson"), Ct);

		// Assert
		Assert.Equal(Hosts.TRANSPORT_ONLY, recording.Session.DeviceType);
		Assert.Equal(TranscriptKind.Cli, recording.Session.Kind);
		Assert.Contains(recording.Entries, entry => entry.Direction == TranscriptDirection.Write && entry.Text!.Contains("show version", StringComparison.Ordinal));
		Assert.Contains(recording.Entries, entry => entry.Direction == TranscriptDirection.Read && entry.Text!.Contains("Acme OS 1.0", StringComparison.Ordinal));
		Assert.Equal(TranscriptDirection.Close, recording.Entries[^1].Direction);
		Assert.Equal(time.Elapsed, recording.Entries[^1].Offset);
	}

	/// <summary>
	/// Verifies that the recording is masked from every source of a secret that the decorator can see: the password, the private key and the key passphrase of the options, the enable secret of the options (which the request does not carry), the password,
	/// the private key and the key passphrase of a credential of the target (which only the request carries), and a value of a secrets contributor of the domain. The device prints one of them in its reply and the recording holds the mask in its place. A credential of
	/// the target replaces the options on the request, so a secret of the options reaches the recording through the options only when a target brings its own.
	/// </summary>
	/// <param name="source">The source of the secret that the device prints.</param>
	[Theory]
	[InlineData("options-password")]
	[InlineData("options-secret")]
	[InlineData("options-private-key")]
	[InlineData("options-passphrase")]
	[InlineData("target-password")]
	[InlineData("target-private-key")]
	[InlineData("target-passphrase")]
	[InlineData("contributor")]
	public async Task AddRecording_Recording_HoldsNoSecretOfAnySource(string source)
	{
		// Arrange
		(string secret, DeviceCredentials? credentials) = source switch
		{
			"options-password" => (LOGIN_PASSWORD, new DeviceCredentials(Username: "netops", Password: TARGET_PASSWORD)),
			"options-secret" => (ENABLE_SECRET, null),
			"options-private-key" => (OPTIONS_KEY, new DeviceCredentials(Username: "netops", Password: TARGET_PASSWORD)),
			"options-passphrase" => (OPTIONS_PASSPHRASE, new DeviceCredentials(Username: "netops", Password: TARGET_PASSWORD)),
			"target-password" => (TARGET_PASSWORD, new DeviceCredentials(Username: "netops", Password: TARGET_PASSWORD)),
			"target-private-key" => (TARGET_KEY, new DeviceCredentials(Username: "netops", PrivateKey: TARGET_KEY)),
			"target-passphrase" => (TARGET_PASSPHRASE, new DeviceCredentials(Username: "netops", PrivateKey: TARGET_KEY, PrivateKeyPassphrase: TARGET_PASSPHRASE)),
			_ => (CONTRIBUTED_SECRET, null),
		};
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "leak " + secret);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(Options())
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device)
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		_ = services.AddSingleton<ISecretsContributor>(new FixedSecrets(CONTRIBUTED_SECRET));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(credentials), "show version", cancellationToken: Ct);
		string text = Assert.Single(await RecordingTextsAsync());

		// Assert
		Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
		Assert.Contains("leak ********", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a recording that has no directory to go to refuses the connection, with a fixed message, before the transport of the protocol is asked for anything.
	/// </summary>
	[Fact]
	public async Task AddRecording_WithoutADirectory_RefusesTheConnectionBeforeOpeningAnything()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()), withDirectory: false);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NO_DIRECTORY, failure.Message);
		Assert.Empty(device.Requests);
	}

	/// <summary>
	/// Verifies that the verb is idempotent for a builder: a second call, in the same callback or in a later one, neither records the decorator again nor wraps the transport twice, so a session leaves exactly one recording.
	/// </summary>
	[Fact]
	public async Task AddRecording_Twice_WrapsTheTransportOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host
			.ConfigureDecorators(static decorators => decorators.AddRecording().AddRecording())
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device)
			.ConfigureDecorators(static decorators => decorators.AddRecording()));

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] recordings = await RecordingTextsAsync();

		// Assert
		Assert.Single(recordings);
		Assert.Equal([new FeatureRecord(FeatureSeams.TRANSPORT_DECORATOR, "recording", FeatureAction.Added, FeatureScope.Domain, null, "GoldBull.NetTiller.Testing")], Hosts.History(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that the decorator is in force for the credential domain of its builder only: a keyed domain with the verb records its sessions, and a domain beside it that has no decorator, while another domain has one, records nothing.
	/// </summary>
	[Fact]
	public async Task AddRecording_OnAKeyedBuilder_RecordsThatDomainOnly()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory lab = new("ssh", time, "Acme OS 1.0");
		ScriptedDeviceFactory plain = new("ssh", time, "Acme OS 1.0");
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(Options(withDirectory: false)).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), plain);
		_ = services.AddNetTiller(Options(), serviceKey: "lab")
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab)
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] afterDefault = await RecordingTextsAsync();
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] afterLab = await RecordingTextsAsync();

		// Assert
		Assert.Empty(afterDefault);
		Assert.Single(afterLab);
		Assert.Single(plain.Requests);
		Assert.Single(lab.Requests);
	}

	/// <summary>
	/// Verifies that a keyed domain masks its recording with the secrets contributors of its own domain: the device prints a value that only the keyed contributor supplies, and a contributor of the default domain does not supply it.
	/// </summary>
	[Fact]
	public async Task AddRecording_OnAKeyedBuilder_MasksTheSecretsOfItsOwnContributors()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory lab = new("ssh", time, "leak " + CONTRIBUTED_SECRET);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(Options(withDirectory: false));
		_ = services.AddNetTiller(Options(), serviceKey: "lab")
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab)
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		_ = services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecrets(CONTRIBUTED_SECRET));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string text = Assert.Single(await RecordingTextsAsync());

		// Assert
		Assert.DoesNotContain(CONTRIBUTED_SECRET, text, StringComparison.Ordinal);
		Assert.Contains("leak ********", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a decorator on the default domain does not record the sessions of a keyed domain that has its own protocol.
	/// </summary>
	[Fact]
	public async Task AddRecording_OnTheDefaultBuilder_DoesNotRecordAKeyedDomain()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory lab = new("ssh", time, "Acme OS 1.0");
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(Options()).ConfigureDecorators(static decorators => decorators.AddRecording());
		_ = services.AddNetTiller(Options(), serviceKey: "lab").UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab);
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);

		// Assert
		Assert.Single(lab.Requests);
		Assert.Empty(await RecordingTextsAsync());
	}

	/// <summary>
	/// Verifies that the decorator leaves the port of a call alone and the domain reporting the descriptor of the wrapped protocol: the transport that is asked for the connection gets the default port of its own protocol (22 for the SSH-like
	/// double, 23 for the Telnet-like one) or the port of the target, and the decorator wrote nothing for a connection that failed.
	/// </summary>
	/// <param name="key">The key of the protocol.</param>
	/// <param name="deviceType">The device type whose platform accepts the login style of the protocol.</param>
	/// <param name="port">The default port of the protocol.</param>
	[Theory]
	[InlineData("ssh", Hosts.TRANSPORT_ONLY, 22)]
	[InlineData("telnet", Hosts.DIALOG_ONLY, 23)]
	public async Task AddRecording_OverAProtocol_KeepsItsKeyAndItsOwnPort(string key, string deviceType, int port)
	{
		// Arrange
		StubTransportFactory factory = new(key);
		TransportDescriptor descriptor = key == "ssh" ? TransportDescriptor.ForSshLike() : TransportDescriptor.ForTelnetLike();
		ServiceCollection services = new();
		_ = services.AddHost(Options(withKey: false)).UseCustomProtocol(Hosts.TEST_OWNER, descriptor, factory).ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		DeviceConnectionException defaulted = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: deviceType), "show version", cancellationToken: Ct));
		DeviceConnectionException named = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, Port: 2222, DeviceType: deviceType), "show version", cancellationToken: Ct));
		bool resolved = provider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? endpoint);

		// Assert
		Assert.Equal(StubTransportFactory.REACHED, defaulted.Message);
		Assert.Equal(StubTransportFactory.REACHED, named.Message);
		Assert.Equal([port, 2222], factory.Ports);
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, port), endpoint);
		Assert.Equal((key, (int?)port), (Assert.Single(provider.GetServices<TransportDescriptor>()).Key, Assert.Single(provider.GetServices<TransportDescriptor>()).DefaultPort));
		Assert.Empty(await RecordingTextsAsync());
	}

	/// <summary>
	/// Verifies that a session factory that the host selected before the verb, which takes no transport factories from the container, cannot be wrapped and that the verb says so with a problem on the decorator seam of the credential domain instead of doing nothing.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_AfterAnotherSessionFactoryWasSelected_ReportsAProblem(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost(Options());
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(Options(), serviceKey: domain);
		_ = target.UseSessionFactory<RefusingSessionFactory>().ConfigureDecorators(static decorators => decorators.AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "recording", domain, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
		Assert.Equal("The recording cannot be put in front of the transport: the session factory of the credential domain is not registered by a factory delegate, which is the only registration that can be given wrapped transport factories.", finding.Text);
	}

	/// <summary>
	/// Verifies what the registration that replaces the session factory hands to the factory it runs: a container whose transport factories of the credential domain come back wrapped, whichever way they are asked for, and still named by their protocol's key,
	/// while the transport factories of any other domain, a keyed service that is not the list of factories, and every other service are the container's own.
	/// </summary>
	/// <param name="domain">The service key of the builder that adds the recording, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_AroundAFactoryRegistration_WrapsTheTransportFactoriesOfItsDomainOnly(string? domain)
	{
		// Arrange
		ManualTimeProvider time = new();
		StubTransportFactory plain = new("ssh");
		StubTransportFactory lab = new("ssh");
		StubTransportFactory third = new("ssh");
		StubTransportFactory upper = new("ssh");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("lab2", third);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("LAB", upper);
		INetTillerBuilder host = services.AddHost(Options()).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), plain);
		INetTillerBuilder labHost = services.AddNetTiller(Options(), serviceKey: "lab").UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view))
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, (provider, _) => CaptureOnCreation(provider, domain, view => seen = view));
		_ = (domain is null ? host : labHost).ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		_ = domain is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(domain);
		IServiceProvider view = seen!;
		IKeyedServiceProvider keyed = Assert.IsAssignableFrom<IKeyedServiceProvider>(view);
		IDeviceTransportFactory[] unkeyedList = [.. view.GetServices<IDeviceTransportFactory>()];
		IDeviceTransportFactory[] keyedList = [.. view.GetKeyedServices<IDeviceTransportFactory>("lab")];
		IEnumerable<IDeviceTransportFactory> keyedOptional = Assert.IsAssignableFrom<IEnumerable<IDeviceTransportFactory>>(keyed.GetKeyedService(typeof(IEnumerable<IDeviceTransportFactory>), "lab"));
		IEnumerable<IDeviceTransportFactory> keyedRequired = Assert.IsAssignableFrom<IEnumerable<IDeviceTransportFactory>>(keyed.GetRequiredKeyedService(typeof(IEnumerable<IDeviceTransportFactory>), "lab"));

		// Assert
		StubTransportFactory[] expectedWrapped = domain is null ? [plain] : [lab];
		IDeviceTransportFactory[] wrapped = domain is null ? unkeyedList : keyedList;
		IDeviceTransportFactory[] untouched = domain is null ? keyedList : unkeyedList;
		IDeviceTransportFactory own = domain is null ? lab : plain;
		Assert.Equal(("ssh", false), (Assert.Single(wrapped).Name, ReferenceEquals(wrapped[0], expectedWrapped[0])));
		Assert.Same(own, Assert.Single(untouched));
		Assert.Equal(domain is null, keyedOptional.Single() == lab);
		Assert.Equal(domain is null, keyedRequired.Single() == lab);
		Assert.Same(lab, keyed.GetKeyedService(typeof(IDeviceTransportFactory), "lab"));
		Assert.Same(third, Assert.Single(view.GetKeyedServices<IDeviceTransportFactory>("lab2")));
		Assert.Same(upper, Assert.Single(view.GetKeyedServices<IDeviceTransportFactory>("LAB")));
		Assert.Same(time, view.GetService(typeof(TimeProvider)));
	}

	/// <summary>
	/// Verifies that the SSH protocol, selected after the verb with its own verb, is the one the recorder wraps: a connection to a port that nothing listens on reaches the transport factory of SSH by its key and fails there with a connection failure, not with
	/// the refusal of a missing transport, and a connection that failed leaves no recording.
	/// </summary>
	[Fact]
	public async Task AddRecording_BeforeUseSshProtocol_ReachesTheSshFactoryByItsKey()
	{
		// Arrange
		int port = LoopbackPorts.ReserveClosed();
		ServiceCollection services = new();
		_ = services.AddHost(options =>
			{
				Options(withKey: false)(options);
				options.ConnectionTimeout = TimeSpan.FromSeconds(10);
			})
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny);
		ServiceProvider provider = Build(services);

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAnyAsync<DeviceConnectionException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("127.0.0.1", port, Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.IsNotType<DeviceUnsupportedException>(failure);
		Assert.Empty(await RecordingTextsAsync());
		Assert.Equal("ssh", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
	}

	/// <summary>
	/// Verifies that the refusal of a missing directory comes from the recorder that stands in front of the transport factory of SSH: the verb that selects SSH after the recorder leaves it in front of the factory, so a connection is refused with the fixed text of the recorder before the SSH
	/// factory is asked to connect, and not with a connection failure of the SSH factory.
	/// </summary>
	[Fact]
	public async Task AddRecording_BeforeUseSshProtocol_WithoutADirectory_RefusesBeforeTheSshFactory()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options(withDirectory: false, withKey: false))
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny);
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("127.0.0.1", LoopbackPorts.ReserveClosed(), Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NO_DIRECTORY, failure.Message);
	}

	/// <summary>
	/// Verifies that a recording that cannot be written fails the connection before anything is opened instead of leaving a session with no recording: the recordings folder cannot be created because a file stands where it should be.
	/// </summary>
	[Fact]
	public async Task AddRecording_WhenTheRecordingsFolderCannotBeCreated_FailsTheConnectionBeforeOpeningAnything()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()));
		_ = Directory.CreateDirectory(_directory);
		await File.WriteAllTextAsync(RecordingsDirectory, "a file where the folder should be", Ct);

		// Act
		_ = await Assert.ThrowsAnyAsync<IOException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct));

		// Assert
		Assert.Empty(device.Requests);
	}

	/// <summary>
	/// Verifies that a keyed domain that has no session factory of its own while the default domain has a session factory that the host selected is not left unrecorded in silence: creating its session factory fails with a fixed message that names the domain.
	/// </summary>
	[Fact]
	public void AddRecording_OnAKeyedDomainThatSharesTheSessionFactoryOfTheDefaultDomain_FailsWhenItIsCreated()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options()).UseSessionFactory<RefusingSessionFactory>();
		_ = services.AddNetTiller(Options(), serviceKey: "lab")
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), new StubTransportFactory("ssh"))
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));

		// Assert
		Assert.Equal("The recording cannot be applied to the credential domain 'lab': its session factory did not take its transport factories from the container.", failure.Message);
	}

	/// <summary>
	/// Verifies that a session factory that the host registered as a factory but that never takes its transport factories from the container is not left unrecorded in silence: creating it fails with a fixed message that names the domain.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_AroundAFactoryThatBuildsItsOwnTransports_FailsWhenItIsCreated(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost(Options());
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(Options(), serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(static _ => new RefusingSessionFactory())
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, static (_, _) => new RefusingSessionFactory());
		_ = target.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => domain is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(domain));

		// Assert
		string where = domain is null ? "the default credential domain" : "the credential domain 'lab'";
		Assert.Equal("The recording cannot be applied to " + where + ": its session factory did not take its transport factories from the container.", failure.Message);
	}

	/// <summary>
	/// Verifies the documented limit of the verb: a session factory that the host selects after the verb replaces the registration that the verb replaced, so the transports are no longer recorded, while the feature log still lists the decorator and no finding is made. The limit is
	/// stated in the public remarks of <c>AddRecording</c> (limit 4); this test pins that it is the behaviour and that it is silent.
	/// </summary>
	[Fact]
	public void AddRecording_BeforeUseSessionFactory_IsDroppedByIt_AsDocumented()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost(Options())
			.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), new StubTransportFactory("ssh"))
			.ConfigureDecorators(static decorators => decorators.AddRecording())
			.UseSessionFactory<RefusingSessionFactory>();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory sessions = provider.GetRequiredService<IDeviceSessionFactory>();

		// Assert
		Assert.IsType<RefusingSessionFactory>(sessions);
		Assert.Equal([new FeatureRecord(FeatureSeams.TRANSPORT_DECORATOR, "recording", FeatureAction.Added, FeatureScope.Domain, null, PACKAGE)], Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, finding => finding.Seam == FeatureSeams.TRANSPORT_DECORATOR);
	}

	/// <summary>
	/// Verifies that a session factory that is registered by type after an earlier registration that is a factory is the one that the verb looks at: the later registration wins at resolution and cannot be wrapped, so the verb reports a problem and does not wrap the
	/// earlier registration, which would leave the recording in silence.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_WhenALaterTypeRegistrationWinsTheSessionFactory_ReportsAProblem(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost(Options());
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(Options(), serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory, RefusingSessionFactory>()
			: services.AddKeyedSingleton<IDeviceSessionFactory, RefusingSessionFactory>(domain);
		_ = target.ConfigureDecorators(static decorators => decorators.AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "recording", domain, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
	}

	/// <summary>
	/// Verifies that two sessions leave two recordings that are told apart by their session ids, that the ids are version 7 identifiers made from the clock of the connection (here a fixed fake clock in 2030), and that the file names carry the time of that clock.
	/// </summary>
	[Fact]
	public async Task AddRecording_Sessions_LeaveRecordingsWithDistinctIdsAndTheTimeOfTheClock()
	{
		// Arrange
		ManualTimeProvider time = new(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		ServiceProvider provider = BuildHost(time, host => host.UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device).ConfigureDecorators(static decorators => decorators.AddRecording()));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		_ = await client.SendCommandAsync(TransportOnlyTarget(), "show version", cancellationToken: Ct);
		string[] files = Directory.GetFiles(RecordingsDirectory, "*.ndjson");
		Guid[] ids = new Guid[files.Length];
		for (int index = 0; index < files.Length; index++)
		{
			ids[index] = (await TranscriptReader.ReadFilesAsync([files[index]], Ct)).Session.SessionId;
		}

		// Assert
		Assert.Equal(2, files.Length);
		Assert.Equal(2, ids.Distinct().Count());
		Assert.All(ids, id => Assert.Equal((7, 2030), (id.Version, YearOfVersion7(id))));
		Assert.All(files, file => Assert.StartsWith("20300102T03", Path.GetFileName(file), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the transport factory that the recorder wraps gets the request and the token of the call as they were given.
	/// </summary>
	[Fact]
	public async Task AddRecording_WrappedFactory_PassesTheRequestAndTheTokenToTheWrappedFactory()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		INetTillerBuilder host = services.AddHost(Options()).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device);
		_ = services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view));
		_ = host.ConfigureDecorators(static decorators => decorators.AddRecording());
		ServiceProvider provider = Build(services);
		_ = provider.GetRequiredService<IDeviceSessionFactory>();
		IDeviceTransportFactory wrapped = Assert.Single(seen!.GetServices<IDeviceTransportFactory>());
		using CancellationTokenSource source = new();
		DeviceTransportRequest request = new() { Host = Hosts.DEVICE_HOST, Port = 22, DeviceType = Hosts.TRANSPORT_ONLY, TimeProvider = time };

		// Act
		IDeviceTransport transport = await wrapped.CreateAsync(request, source.Token);
		await transport.DisposeAsync();

		// Assert
		Assert.Same(request, Assert.Single(device.Requests));
		Assert.Equal(source.Token, Assert.Single(device.Tokens));
	}

	private static int YearOfVersion7(Guid id)
	{
		byte[] bytes = id.ToByteArray(bigEndian: true);
		long milliseconds = 0;
		for (int index = 0; index < 6; index++)
		{
			milliseconds = (milliseconds << 8) | bytes[index];
		}

		return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).Year;
	}

	private static RefusingSessionFactory CaptureOnCreation(IServiceProvider provider, string? domain, Action<IServiceProvider> capture)
	{
		// Takes the transport factories of its domain from the container, as the built-in session factory does, and keeps the container it was given.
		_ = domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain);
		capture(provider);
		return new RefusingSessionFactory();
	}

	private sealed class FixedSecrets(string secret) : ISecretsContributor
	{
		public IEnumerable<string?> GetSecrets() => [secret];
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class RefusingSessionFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
