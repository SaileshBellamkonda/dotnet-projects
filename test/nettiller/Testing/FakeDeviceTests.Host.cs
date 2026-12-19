// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The part of the tests of the fake device that builds a host the way an application does: the verb that selects the fake-device protocol, the session that the client opens over it through the drivers of the registry, the port it uses, the state a configuration
/// call leaves on the device, and the failure that a faulted commit shows to the client.
/// </summary>
/// <remarks>
/// A test registers a <see cref="ManualTimeProvider"/> as the <see cref="TimeProvider"/> of the container, as the fake device requires, and asks the <see cref="InMemoryDevices"/> directory of the container for the device that the call talked to.
/// </remarks>
public sealed partial class FakeDeviceTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private const string CANDIDATE_PLATFORM = "candidate_test";

	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private readonly List<ServiceProvider> _providers = [];

	private static DeviceTarget CandidateTarget(string host = "lab1") => new(host, DeviceType: CANDIDATE_PLATFORM);

	private static ConfigOptions Commit() => new() { CommitAfter = true };

	private ServiceProvider BuildHost(Func<INetTillerBuilder, INetTillerBuilder> compose, Action<NetTillerOptions>? configure = null, bool withManualClock = true)
	{
		ServiceCollection services = new();
		if (withManualClock)
		{
			_ = services.AddSingleton<TimeProvider>(_time);
		}

		_ = compose(services.AddHost(configure));
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	// A host whose credential domain talks to the fake device and whose registry also holds the platform of the neutral dialogue of the device, served by the driver that a description needs.
	private ServiceProvider BuildCandidateHost() =>
		BuildHost(static host => host
			.ConfigureDrivers(static drivers =>
			{
				PlatformDescriptor platform = CandidateDescriptors.Base();
				_ = drivers.AddDriver(platform, () => new DescriptorDriver(platform));
			})
			.UseFakeDeviceProtocol());

	#region The verb

	/// <summary>
	/// Verifies that the verb after <c>UseSshProtocol</c> makes the fake device the active protocol of the credential domain, with the descriptor and the factory of the fake device and nothing of SSH, while the options, the validator and the capability providers of SSH
	/// stay registered (that they are not used is the next test).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseFakeDeviceProtocol_AfterUseSshProtocol_MakesTheFakeDeviceActiveAndLeavesTheSshRegistrationsInPlace()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny)
			.UseFakeDeviceProtocol());

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct);

		// Assert
		Assert.Equal("fake", Assert.Single(provider.GetServices<TransportDescriptor>()).Key);
		Assert.Equal("fake", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
		Assert.Empty(provider.GetServices<ISecretsContributor>());
		Assert.Equal(SshHostKeyVerificationMode.AcceptAny, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.HostKeyVerification);
		Assert.Single(provider.GetServices<IValidateOptions<SshOptions>>());
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, "fake", FeatureAction.Replaced, FeatureScope.Domain, null, PACKAGE), Assert.Single(Hosts.Records(provider, FeatureSeams.SESSION_PROTOCOL)));
		Assert.Equal(3, Hosts.Records(provider, FeatureSeams.CAPABILITY_PROVIDER).Length);
		Assert.Equal([22], provider.GetRequiredService<InMemoryDevices>().For("lab1").Ports);
	}

	/// <summary>
	/// Verifies that the options of SSH are inert while the fake device is the protocol of the domain: options that the SSH validator refuses (a default port of zero) stay registered and fail whoever reads them, and a session over the fake device opens and runs a
	/// command all the same, on the nominal port of the fake device and not on the default port of SSH, because nothing of the session reads them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverTheFakeDeviceAfterUseSshProtocolWithRefusedOptions_NeverReadsTheSshOptions()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host
			.UseSshProtocol(static ssh => ssh.DefaultPort = 0)
			.UseFakeDeviceProtocol());

		// Act
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue);
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct);

		// Assert
		Assert.Contains("DefaultPort must be from 1 to 65535.", refused.Failures);
		Assert.Equal([22], provider.GetRequiredService<InMemoryDevices>().For("lab1").Ports);
	}

	/// <summary>
	/// Verifies that the verb registers one directory of devices for the container, however often it is called and however many credential domains use it, and that the transport factory of a keyed domain talks to that directory.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseFakeDeviceProtocol_OnSeveralBuilders_SharesOneDirectoryOfDevices()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost().UseFakeDeviceProtocol().UseFakeDeviceProtocol();
		_ = services.AddNetTiller(configure: null, serviceKey: "lab").UseFakeDeviceProtocol();
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct);
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("lab2", DeviceType: "generic"), "show version", cancellationToken: Ct);

		// Assert
		InMemoryDevices devices = Assert.Single(provider.GetServices<InMemoryDevices>());
		Assert.Equal([22], devices.For("lab1").Ports);
		Assert.Equal([22], devices.For("lab2").Ports);
	}

	#endregion

	#region The session

	/// <summary>
	/// Verifies that the port of a session over the fake device is the port of the target, then the port of the options, then the nominal default port, and is recorded on the device that the call talked to.
	/// </summary>
	/// <param name="targetPort">The port that the target names, or <see langword="null"/>.</param>
	/// <param name="optionsPort">The port that the options name, or <see langword="null"/>.</param>
	/// <param name="expected">The port that the connection is expected to use.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(null, null, 22)]
	[InlineData(2222, null, 2222)]
	[InlineData(null, 830, 830)]
	[InlineData(2222, 830, 2222)]
	public async Task SendCommandAsync_OverTheFakeDevice_UsesTheNominalDefaultPortWhenNoneIsNamed(int? targetPort, int? optionsPort, int expected)
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol(), options => options.Port = optionsPort);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("lab1", Port: targetPort, DeviceType: "generic"), "show version", cancellationToken: Ct);

		// Assert
		Assert.Equal([expected], provider.GetRequiredService<InMemoryDevices>().For("lab1").Ports);
	}

	/// <summary>
	/// Verifies that a driver accepts the fake device by login style: the generic driver of the registry, whose platform lists the login style of the protocol, opens a session, and a platform that lists another login style is refused with the fixed text of an unsupported
	/// protocol before the device is asked for a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverTheFakeDevice_IsAcceptedByLoginStyle()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol());
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct);
		_ = await client.SendCommandAsync(new DeviceTarget("lab2", DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			client.SendCommandAsync(new DeviceTarget("lab3", DeviceType: Hosts.DIALOG_ONLY), "show version", cancellationToken: Ct));

		// Assert
		InMemoryDevices devices = provider.GetRequiredService<InMemoryDevices>();
		Assert.Equal(NOT_SUPPORTED, refusal.Message);
		Assert.Equal([22], devices.For("lab1").Ports);
		Assert.Equal([22], devices.For("lab2").Ports);
		Assert.Empty(devices.For("lab3").Ports);
	}

	/// <summary>
	/// Verifies that a container whose time provider is not a manual clock is refused with a fixed message that says what to register, before anything is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverTheFakeDeviceWithoutAManualClock_IsRefused()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol(), withManualClock: false);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal("The fake device needs a ManualTimeProvider as the TimeProvider of the container.", refusal.Message);
		Assert.Empty(provider.GetRequiredService<InMemoryDevices>().For("lab1").Ports);
	}

	/// <summary>
	/// Verifies that a file transfer over the fake device is refused by the client with the fixed text of a protocol that has no file channel, before any connection is opened: the descriptor of the protocol declares none, and the device never sees a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_OverTheFakeDevice_IsRefusedBeforeAnyConnectionIsOpened()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().TransferFileAsync(new DeviceTarget("lab1", DeviceType: "generic"), new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "flash:/config.txt", LocalPath = "config.txt" }, Ct));

		// Assert
		Assert.Equal("File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.", refusal.Message);
		Assert.Empty(provider.GetRequiredService<InMemoryDevices>().For("lab1").Ports);
	}

	/// <summary>
	/// Verifies that the ports that the device returned for the connections made so far are a copy: a later connection does not change the list that was read before it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Ports_ReadBeforeALaterConnection_IsACopyThatTheConnectionDoesNotReach()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol());
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		_ = await client.SendCommandAsync(new DeviceTarget("lab1", DeviceType: "generic"), "show version", cancellationToken: Ct);
		IReadOnlyList<int> before = device.Ports;

		// Act
		_ = await client.SendCommandAsync(new DeviceTarget("lab1", Port: 2222, DeviceType: "generic"), "show version", cancellationToken: Ct);

		// Assert
		Assert.Equal([22], before);
		Assert.Equal([22, 2222], device.Ports);
	}

	#endregion

	#region The factory

	/// <summary>
	/// Verifies what the transport factory of the protocol answers to a caller that reaches it directly: a connection to the device of the host on the port of the request, a refusal of a connection without a shell and of a clock that is not a manual one, with fixed
	/// messages and nothing opened, and the cancellation of a token that is already canceled.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CreateAsync_OnTheFactoryOfTheProtocol_OpensARecordedConnectionOrRefusesWithFixedMessages()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host.UseFakeDeviceProtocol());
		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		InMemoryDevices devices = provider.GetRequiredService<InMemoryDevices>();
		DeviceTransportRequest request = new() { Host = "lab1", Port = 2200, DeviceType = "generic", TimeProvider = _time };
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		await using IDeviceTransport opened = await factory.CreateAsync(request, Ct);
		DeviceUnsupportedException noShell = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(new DeviceTransportRequest { Host = "lab2", Port = 22, DeviceType = "generic", TimeProvider = _time, OpenShell = false }, Ct));
		DeviceUnsupportedException noClock = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await factory.CreateAsync(new DeviceTransportRequest { Host = "lab3", Port = 22, DeviceType = "generic", TimeProvider = TimeProvider.System }, Ct));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await factory.CreateAsync(new DeviceTransportRequest { Host = "lab4", Port = 22, DeviceType = "generic", TimeProvider = _time }, canceled.Token));
		ArgumentNullException missing = await Assert.ThrowsAsync<ArgumentNullException>(async () => await factory.CreateAsync(null!, Ct));

		// Assert
		Assert.Equal("fake", factory.Name);
		Assert.Equal("Welcome\r\nlab1>", opened.ReadAvailable());
		Assert.Equal([2200], devices.For("lab1").Ports);
		Assert.Equal("The fake device serves no connection without a shell: file transfer is not available over the fake-device protocol.", noShell.Message);
		Assert.Equal("The fake device needs a ManualTimeProvider as the TimeProvider of the container.", noClock.Message);
		Assert.Equal("request", missing.ParamName);
		Assert.Empty(devices.For("lab2").Ports);
		Assert.Empty(devices.For("lab3").Ports);
		Assert.Empty(devices.For("lab4").Ports);
	}

	#endregion

	#region The state through a driver

	/// <summary>
	/// Verifies that a configuration call through a real client and a driver of the registry stages its lines on the fake device, commits them, and leaves them in the running configuration, in one commit, with the candidate empty.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithACommit_LeavesTheLinesRunningOnTheFakeDevice()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendConfigAsync(CandidateTarget(), ["set a", "set b"], Commit(), Ct);

		// Assert
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		Assert.Equal(["set a", "set b"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Commits);
		Assert.Equal([22], device.Ports);
	}

	/// <summary>
	/// Verifies that lines that a session stages without a commit are staged and not running while the session is open, that they are still on the device when the session has ended, and that a later session on the same device finds them and commits them: the candidate
	/// belongs to the device and outlives the connection that staged it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithoutACommit_LeavesTheCandidateForALaterSession()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");

		// Act
		(IReadOnlyList<string> staged, IReadOnlyList<string> running) = await client.ExecuteAsync(CandidateTarget(), async (session, token) =>
		{
			_ = await session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false }, token);
			return (device.Candidate, device.Running);
		}, Ct);
		IReadOnlyList<string> leftBehind = device.Candidate;
		_ = await client.ExecuteAsync(CandidateTarget(), (session, token) => session.CommitAsync(cancellationToken: token), Ct);

		// Assert
		Assert.Equal(["set a"], staged);
		Assert.Empty(running);
		Assert.Equal(["set a"], leftBehind);
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Commits);
		Assert.Equal([22, 22], device.Ports);
	}

	/// <summary>
	/// Verifies that a configuration call that saves persists the running configuration on the fake device, and that a reload then brings back exactly what was saved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithACommitAndASave_PersistsTheConfigurationAcrossAReload()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		_ = await client.SendConfigAsync(CandidateTarget(), ["set a"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);
		_ = await client.SendConfigAsync(CandidateTarget(), ["set b"], Commit(), Ct);

		// Act
		IReadOnlyList<string> beforeReload = device.Running;
		device.Reload();

		// Assert
		Assert.Equal(["set a", "set b"], beforeReload);
		Assert.Equal(["set a"], device.Startup);
		Assert.Equal(["set a"], device.Running);
		Assert.Equal(1, device.Saves);
	}

	/// <summary>
	/// Verifies that a line that the device refuses makes the call fail and is kept apart on the device, and that nothing of the call is running.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithARefusedLine_FailsAndNothingIsRunning()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendConfigAsync(CandidateTarget(), ["set a", "bad line"], new ConfigOptions { CommitAfter = true, ErrorPattern = "^% Error" }, Ct));

		// Assert
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		Assert.Equal(["bad line"], device.Rejected);
		Assert.Empty(device.Running);
		Assert.Equal(0, device.Commits);
	}

	#endregion

	#region The faults through a driver

	/// <summary>
	/// Verifies that a device that drops before the commit leaves the client with an unknown outcome, as the client sees only that the answer never came, while the device shows that nothing was applied: the candidate is untouched and nothing is running.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceDropsBeforeTheCommit_LeavesAnUnknownOutcomeAndNothingRunning()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		device.Fault = InMemoryDeviceFault.DropBeforeCommit;

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendConfigAsync(CandidateTarget(), ["set a"], Commit(), Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.Empty(device.Running);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal(0, device.Commits);
	}

	/// <summary>
	/// Verifies that a device that drops after the commit leaves the client with the same unknown outcome as a drop before it, while the device shows the difference: the commit is applied and the candidate is running.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceDropsAfterTheCommit_LeavesAnUnknownOutcomeAndTheCommitRunning()
	{
		// Arrange
		ServiceProvider provider = BuildCandidateHost();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For("lab1");
		device.Fault = InMemoryDeviceFault.DropAfterCommit;

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendConfigAsync(CandidateTarget(), ["set a"], Commit(), Ct));

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.Equal(["set a"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.Commits);
	}

	#endregion

	private async ValueTask DisposeProvidersAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}
	}
}
