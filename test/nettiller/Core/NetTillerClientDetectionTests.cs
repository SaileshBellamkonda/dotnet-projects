// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Detection;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="INetTillerClient.DetectDeviceTypeAsync"/> through the client: the session it opens, the hint it passes on, the transport it asks for, the detector that can be replaced, and the
/// default implementation of the interface.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientDetectionTests : IDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	private ClientRig Rig(FakeDeviceSessionFactory sessions, Action<NetTillerOptions>? configure = null, IDeviceTypeDetector? detector = null, DeviceDriverRegistry? registry = null)
	{
		ClientRig rig = new(configure, sessions: sessions, time: _time, detector: detector, registry: registry);
		_disposables.Add(rig);
		return rig;
	}

	/// <summary>
	/// Verifies that detection opens one generic session whatever device type the options name, runs the signatures on it, and reports the platform. The enable mode is not entered and the session is closed.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_OpensAGenericSessionAndReportsThePlatform()
	{
		// Arrange
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Vyos.Attach(_time));
		ClientRig rig = Rig(sessions, static o => o.DeviceType = "cisco_ios");

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.Equal("vyos", result.BestMatch);
		Assert.Equal("generic", Assert.Single(sessions.Connections).DeviceType);
		Assert.True(Assert.Single(sessions.Transports).Disposed);
	}

	/// <summary>
	/// Verifies that the device type of the target is the hint: its session setup is sent before the first probe.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithTheDeviceTypeOfTheTarget_PassesItAsTheHint()
	{
		// Arrange
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Of("huawei").Attach(_time, withBanner: false));
		ClientRig rig = Rig(sessions);

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "huawei"), cancellationToken: Ct);

		// Assert
		Assert.Equal("huawei", result.BestMatch);
		Assert.Contains("screen-length 0 temporary\n", Assert.Single(sessions.Transports).Writes);
	}

	/// <summary>
	/// Verifies that the options of detection reach the detector.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithOptions_HandsThemToTheDetector()
	{
		// Arrange
		RecordingDetector detector = new();
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Linux.Attach(_time));
		ClientRig rig = Rig(sessions, detector: detector);
		DeviceTypeDetectionOptions options = new() { EarlyStopAccuracy = 90 };

		// Act
		_ = await rig.Client.DetectDeviceTypeAsync(ClientRig.Target, options, Ct);

		// Assert
		Assert.Same(options, detector.Options);
		Assert.Equal("generic", detector.SessionDeviceType);
		Assert.Equal("linux", detector.Hint);
	}

	/// <summary>
	/// Verifies that a replaced detector decides the result, and that its result is returned as it is.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithAReplacedDetector_ReturnsItsResult()
	{
		// Arrange
		RecordingDetector detector = new() { Result = new DeviceTypeDetectionResult([new DeviceTypeMatch("arista_eos", 42)], "arista_eos", 42) };
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Linux.Attach(_time));
		ClientRig rig = Rig(sessions, detector: detector);

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.Equal("arista_eos", result.BestMatch);
		Assert.Equal(1, detector.Calls);
	}

	/// <summary>
	/// Verifies that a hint that is not a registered device type does not fail detection: it is ignored.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithAnUnregisteredDeviceType_IgnoresTheHint()
	{
		// Arrange
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Frr.Attach(_time));
		ClientRig rig = Rig(sessions);

		// Act
		DeviceTypeDetectionResult result = await rig.Client.DetectDeviceTypeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "no_such_platform"), cancellationToken: Ct);

		// Assert
		Assert.Equal("frr", result.BestMatch);
	}

	/// <summary>
	/// Verifies that detection in a credential domain that selected Telnet probes with the generic device type over Telnet, which the transport of the Telnet package refuses while Telnet is off, and that the SSH transport is not asked: the probe follows the protocol of the domain and not a device type.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_OverTheTelnetProtocol_ProbesWithTheGenericDeviceTypeOverTelnet()
	{
		// Arrange
		ScriptedTransportFactory ssh = new(TestProtocols.SSH, _time);
		RefusingTelnet telnet = new();
		ClientRig rig = new(sessions: new DeviceSessionFactory([ssh, telnet]), time: _time, transport: TransportDescriptor.ForTelnetLike());
		_disposables.Add(rig);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.DetectDeviceTypeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "cisco_ios"), cancellationToken: Ct));

		// Assert
		Assert.Equal("Telnet is disabled.", failure.Message);
		Assert.Equal("generic", Assert.Single(telnet.Requests).DeviceType);
		Assert.Empty(ssh.Requests);
	}

	/// <summary>
	/// Verifies that detection runs through the filters and takes a lease on the device like every other operation.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_RunsThroughTheFiltersAndTakesALease()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Frr.Attach(_time));
		ClientRig rig = new(sessions: sessions, time: _time, filters: [filter], eventLog: events);
		_disposables.Add(rig);

		// Act
		_ = await rig.Client.DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.Equal(["f:before", "lease:acquire", "lease:release", "f:after"], events.Events);
		DeviceOperationContext context = Assert.Single(filter.Contexts);
		Assert.Equal(DeviceOperationKind.DetectDeviceType, context.Kind);
		Assert.Equal(0, context.CommandCount);
		Assert.Equal("generic", context.DeviceType);
	}

	/// <summary>
	/// Verifies that missing arguments are refused and that a cancelled token ends the call at once.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_WithMissingArguments_Throws()
	{
		// Arrange
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Frr.Attach(_time));
		ClientRig rig = Rig(sessions);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.DetectDeviceTypeAsync(null!, cancellationToken: Ct));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: cancelled.Token));
		Assert.Empty(sessions.Connections);
	}

	/// <summary>
	/// Verifies that the detector the container registers is the one over the driver registry, that a detector the application registered first is kept, and that a keyed domain falls back to the shared detector
	/// unless it has its own.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_RegistersTheDetectorAndKeepsAReplacement()
	{
		// Arrange
		ServiceCollection defaults = new();
		defaults.AddSingleton<TimeProvider>(_time);
		defaults.AddNetTiller(Domain).UseSshLikeProtocol();
		RecordingDetector replacement = new();
		ServiceCollection replaced = new();
		replaced.AddSingleton<TimeProvider>(_time);
		replaced.AddSingleton<IDeviceTypeDetector>(replacement);
		replaced.AddNetTiller(Domain).UseSshLikeProtocol();
		RecordingDetector keyed = new();
		replaced.AddKeyedSingleton<IDeviceTypeDetector>("lab", keyed);
		FakeDeviceSessionFactory sessions = new(_ => DetectionDevices.Linux.Attach(_time));
		replaced.AddSingleton<IDeviceSessionFactory>(sessions);
		replaced.AddNetTiller(Domain, "lab").UseSshLikeProtocol();
		replaced.AddNetTiller(Domain, "other").UseSshLikeProtocol();

		// Act
		await using ServiceProvider provider = defaults.BuildServiceProvider();
		await using ServiceProvider custom = replaced.BuildServiceProvider();
		_ = await custom.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);
		_ = await custom.GetRequiredKeyedService<INetTillerClient>("lab").DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);
		_ = await custom.GetRequiredKeyedService<INetTillerClient>("other").DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		Assert.Equal(2, replacement.Calls);
		Assert.Equal(1, keyed.Calls);
	}

	/// <summary>
	/// Verifies the default implementation of the interface, for a client that does not override it: it is not supported, because it has no detector and no session of its own to run one on. It opens no session
	/// through <see cref="INetTillerClient.ExecuteAsync{T}"/> and reaches no built-in detector; the client of <c>AddNetTiller</c> overrides the method and uses the detector of its container.
	/// </summary>
	[Fact]
	public async Task DetectDeviceTypeAsync_OnAClientThatKeepsTheDefault_IsNotSupported()
	{
		// Arrange
		DefaultMethodClient client = new(_time, DetectionDevices.Frr);

		// Act
		NotSupportedException failure = await Assert.ThrowsAsync<NotSupportedException>(() => ((INetTillerClient)client).DetectDeviceTypeAsync(new DeviceTarget(ClientRig.HOST, DeviceType: "frr"), cancellationToken: Ct));

		// Assert
		Assert.Contains("does not support device type detection", failure.Message, StringComparison.Ordinal);
		Assert.Null(client.SessionDeviceType);
		await Assert.ThrowsAsync<ArgumentNullException>(() => ((INetTillerClient)client).DetectDeviceTypeAsync(null!, cancellationToken: Ct));
	}

	private sealed class RecordingDetector : IDeviceTypeDetector
	{
		public int Calls { get; private set; }

		public DeviceTypeDetectionOptions? Options { get; private set; }

		public string? Hint { get; private set; }

		public string? SessionDeviceType { get; private set; }

		public DeviceTypeDetectionResult Result { get; init; } = new([], null, 0);

		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default)
		{
			Calls++;
			Options = options;
			Hint = hintedDeviceType;
			SessionDeviceType = session.DeviceType;
			return Task.FromResult(Result);
		}
	}

	private sealed class RefusingTelnet : IDeviceTransportFactory
	{
		private readonly List<DeviceTransportRequest> _requests = [];

		public string Name => TestProtocols.TELNET;

		public IReadOnlyList<DeviceTransportRequest> Requests => _requests;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			_requests.Add(request);
			throw new DeviceUnsupportedException("Telnet is disabled.");
		}
	}

	/// <summary>A client that keeps the default method: it can run an operation on a session over a scripted device, which the default method must not ask for.</summary>
	private sealed class DefaultMethodClient(ManualTimeProvider time, DetectionDevice device) : INetTillerClient
	{
		public string? SessionDeviceType { get; private set; }

		public async Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
		{
			SessionDeviceType = target.DeviceType;
			await using DeviceSession session = await TestSessions.OpenAsync(target.DeviceType!, device.Attach(time), time);
			return await operation(session, cancellationToken);
		}

		public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
