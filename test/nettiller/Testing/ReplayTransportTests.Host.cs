// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using GoldBull.NetTiller.Protocol.Ssh;

namespace GoldBull.NetTiller.Testing;

public sealed partial class ReplayTransportTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	private const string NO_PROTOCOL = "No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.";

	private const string NO_RECORDING = "The replay protocol has no recording for this host.";

	private const string NO_SHELL = "The replay protocol serves no connection without a shell: file transfer is not available over the replay protocol.";

	private const string NO_MANUAL_CLOCK = "The replay protocol needs a ManualTimeProvider as the TimeProvider of the container.";

	private readonly List<ServiceProvider> _providers = [];

	private static DeviceTarget Target(string host = Hosts.DEVICE_HOST) => new(host, DeviceType: Hosts.TRANSPORT_ONLY);

	private async Task DisposeProvidersAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	private ServiceProvider BuildHost(Func<INetTillerBuilder, INetTillerBuilder> compose, Action<NetTillerOptions>? configure = null, bool withManualClock = true)
	{
		ServiceCollection services = new();
		if (withManualClock)
		{
			_ = services.AddSingleton<TimeProvider>(_time);
		}

		_ = compose(services.AddHost(configure));
		return Build(services);
	}

	// Puts a factory in front of the replay factory that the verb registered for the default domain, so a test sees the ports of the requests that reach it: the factory of the verb is still the one that serves them.
	private static void ObservePorts(ServiceCollection services)
	{
		ServiceDescriptor registered = services.Last(static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory) && descriptor.ServiceKey is null);
		_ = services.Remove(registered);
		_ = services.AddSingleton(provider => new PortProbeFactory((IDeviceTransportFactory)registered.ImplementationFactory!(provider)));
		_ = services.AddSingleton<IDeviceTransportFactory>(static provider => provider.GetRequiredService<PortProbeFactory>());
	}

	// Runs one command over a scripted device with the recording in front of its transport, and returns what the transcript of the session holds and what the command returned.
	private async Task<(SessionRecording Recording, string Output)> RecordAsync()
	{
		ManualTimeProvider time = new();
		ScriptedDeviceFactory device = new("ssh", time, "Acme OS 1.0", "up 3 days");
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddHost(options =>
		{
			options.Username = "netops";
			options.Password = "login-p4ssword-x";
			options.SessionLogDirectory = _directory;
		}).ConfigureDecorators(static decorators => decorators.AddRecording()).UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device);
		ServiceProvider provider = Build(services);

		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show version", cancellationToken: Ct);

		string file = Assert.Single(Directory.GetFiles(Path.Combine(_directory, "recordings"), "*.ndjson"));
		return (await TranscriptReader.ReadFilesAsync([file], Ct), result.Output);
	}

	#region The verb

	/// <summary>
	/// Verifies that the verb after <c>UseSshProtocol</c> makes replay the active protocol of the credential domain, with the descriptor and the factory of the replay and nothing of SSH, while the options, the validator and the capability providers of SSH stay registered (that they are not
	/// used is the next test).
	/// </summary>
	[Fact]
	public void UseReplayProtocol_AfterUseSshProtocol_MakesReplayActiveAndLeavesTheSshRegistrationsInPlace()
	{
		// Arrange
		ServiceProvider provider = BuildHost(static host => host
			.UseSshProtocol(static ssh => ssh.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny)
			.UseReplayProtocol());

		// Assert
		Assert.Equal("replay", Assert.Single(provider.GetServices<TransportDescriptor>()).Key);
		Assert.Equal("replay", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
		Assert.Empty(provider.GetServices<ISecretsContributor>());
		Assert.Equal(SshHostKeyVerificationMode.AcceptAny, provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue.HostKeyVerification);
		Assert.Single(provider.GetServices<IValidateOptions<SshOptions>>());
		Assert.Equal(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, "replay", FeatureAction.Replaced, FeatureScope.Domain, null, PACKAGE), Assert.Single(Hosts.Records(provider, FeatureSeams.SESSION_PROTOCOL)));
		Assert.Equal(3, Hosts.Records(provider, FeatureSeams.CAPABILITY_PROVIDER).Length);
	}

	/// <summary>
	/// Verifies that the options of SSH are inert while replay is the protocol of the domain: options that the SSH validator refuses (a default port of zero) stay registered and fail whoever reads them, and a session over the replay opens and runs a command all the same, on the nominal
	/// port of the replay and not on the default port of SSH, because nothing of the session reads them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverReplayAfterUseSshProtocolWithRefusedOptions_NeverReadsTheSshOptions()
	{
		// Arrange
		(SessionRecording recording, string output) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost().UseSshProtocol(static ssh => ssh.DefaultPort = 0).UseReplayProtocol();
		ObservePorts(services);
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue);
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show version", cancellationToken: Ct);

		// Assert
		Assert.Contains("DefaultPort must be from 1 to 65535.", refused.Failures);
		Assert.Equal(output, result.Output);
		Assert.Equal([22], provider.GetRequiredService<PortProbeFactory>().Ports);
	}

	/// <summary>
	/// Verifies that the verb registers one directory of recordings for the container, however often it is called and however many credential domains use it, so a recording that is set once is replayed by every domain that selected the replay protocol.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseReplayProtocol_OnSeveralBuilders_SharesOneDirectoryOfRecordings()
	{
		// Arrange
		(SessionRecording recording, string output) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost().UseReplayProtocol().UseReplayProtocol();
		_ = services.AddNetTiller(configure: null, serviceKey: "lab").UseReplayProtocol();
		ServiceProvider provider = Build(services);
		ReplayRecordings recordings = Assert.Single(provider.GetServices<ReplayRecordings>());
		recordings.Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		CommandResult fromTheLab = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target(), "show version", cancellationToken: Ct);
		CommandResult fromTheDefault = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show version", cancellationToken: Ct);

		// Assert
		Assert.Equal(output, fromTheLab.Output);
		Assert.Equal(output, fromTheDefault.Output);
	}

	/// <summary>
	/// Verifies that recordings can be set for several hosts from several threads at once, all starting together: every host replays its own recording afterwards and none was lost.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Set_ForSeveralHostsFromSeveralThreadsAtOnce_KeepsEveryRecording()
	{
		// Arrange
		(SessionRecording recording, string output) = await RecordAsync();
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		ReplayRecordings recordings = provider.GetRequiredService<ReplayRecordings>();
		string[] hosts = [.. Enumerable.Range(0, 8).Select(static index => "device-" + index.ToString(CultureInfo.InvariantCulture) + ".example")];
		using Barrier barrier = new(hosts.Length);

		// Act
		await Task.WhenAll(hosts.Select(host => Task.Factory.StartNew(
			() =>
			{
				Assert.True(barrier.SignalAndWait(TimeSpan.FromSeconds(30), Ct));
				recordings.Set(host, recording, ReplayMode.Tolerant);
			},
			Ct,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default)));
		string[] outputs = new string[hosts.Length];
		for (int index = 0; index < hosts.Length; index++)
		{
			outputs[index] = (await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(hosts[index]), "show version", cancellationToken: Ct)).Output;
		}

		// Assert
		Assert.All(outputs, text => Assert.Equal(output, text));
	}

	/// <summary>
	/// Verifies that a replay descriptor on a keyed domain does not affect another domain: the keyed domain replays the recording and the default domain, which selected no protocol, is refused with the fixed text of a domain without one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseReplayProtocol_OnAKeyedDomain_LeavesTheDefaultDomainWithoutAProtocol()
	{
		// Arrange
		(SessionRecording recording, string output) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost();
		_ = services.AddNetTiller(configure: null, serviceKey: "lab").UseReplayProtocol();
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		CommandResult fromTheLab = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target(), "show version", cancellationToken: Ct);
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(output, fromTheLab.Output);
		Assert.Equal(NO_PROTOCOL, refusal.Message);
		Assert.Equal("replay", Assert.Single(provider.GetKeyedServices<TransportDescriptor>("lab")).Key);
		Assert.Empty(provider.GetServices<TransportDescriptor>());
	}

	#endregion

	#region The session

	/// <summary>
	/// Verifies that a session over the replay protocol through a real driver returns what the recorded session returned, in each mode, with the recording in the directory that the verb registered: the recording is read back from the file that the recording decorator wrote.
	/// </summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ReplayMode.Strict)]
	[InlineData(ReplayMode.Tolerant)]
	[InlineData(ReplayMode.Fuzzy)]
	public async Task SendCommandAsync_OverTheReplayOfARecordedSession_ReturnsWhatTheRecordedSessionReturned(ReplayMode mode)
	{
		// Arrange
		(SessionRecording recording, string output) = await RecordAsync();
		ServiceProvider provider = BuildHost(static host => host.UseReplayProtocol());
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, mode);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target(), "show version", cancellationToken: Ct);

		// Assert
		Assert.Contains("Acme OS 1.0", result.Output, StringComparison.Ordinal);
		Assert.Equal(output, result.Output);
	}

	/// <summary>
	/// Verifies that a session over a recording through a real driver is accepted by login style and not by another test: a driver whose platform lists only the in-band dialog refuses the replay protocol before the factory of the verb is asked for anything.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OverAPlatformThatDoesNotListTheLogin_IsRefusedBeforeTheReplayFactory()
	{
		// Arrange
		(SessionRecording recording, _) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost().UseReplayProtocol();
		ObservePorts(services);
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: Hosts.DIALOG_ONLY), "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal(NOT_SUPPORTED, refusal.Message);
		Assert.Empty(provider.GetRequiredService<PortProbeFactory>().Ports);
	}

	/// <summary>
	/// Verifies that the port of a session over the replay is the port of the target, then the port of the options, then the nominal default port, when the factory of the verb serves the call.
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
	public async Task SendCommandAsync_OverTheReplay_UsesTheNominalDefaultPortWhenNoneIsNamed(int? targetPort, int? optionsPort, int expected)
	{
		// Arrange
		(SessionRecording recording, _) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost(options => options.Port = optionsPort).UseReplayProtocol();
		ObservePorts(services);
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(Hosts.DEVICE_HOST, Port: targetPort, DeviceType: Hosts.TRANSPORT_ONLY), "show version", cancellationToken: Ct);

		// Assert
		Assert.Equal([expected], provider.GetRequiredService<PortProbeFactory>().Ports);
	}

	/// <summary>
	/// Verifies that a transfer of a file over the replay protocol is refused by the client before a connection is opened, because the descriptor of the protocol declares no file channel.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_OverTheReplay_IsRefusedBeforeAnyConnectionIsOpened()
	{
		// Arrange
		(SessionRecording recording, _) = await RecordAsync();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddHost().UseReplayProtocol();
		ObservePorts(services);
		ServiceProvider provider = Build(services);
		provider.GetRequiredService<ReplayRecordings>().Set(Hosts.DEVICE_HOST, recording, ReplayMode.Tolerant);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() =>
			provider.GetRequiredService<INetTillerClient>().TransferFileAsync(new DeviceTarget(Hosts.DEVICE_HOST, DeviceType: "generic"), new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "flash:/config.txt", LocalPath = "config.txt" }, Ct));

		// Assert
		Assert.Equal("File transfer is not supported over the session protocol of this credential domain, which has no file channel. Select a protocol that carries one with the matching Use...Protocol verb.", refusal.Message);
		Assert.Empty(provider.GetRequiredService<PortProbeFactory>().Ports);
	}

	#endregion
}
