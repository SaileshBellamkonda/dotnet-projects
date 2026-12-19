// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerClient"/> over scripted devices: the command operations, credential precedence, failure handling, the limit of sessions to one device, and telemetry.
/// The rows that run on an IOS device and the rows of the configuration retrieval are in the other parts of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerClientTests : IDisposable
{
	private const string HOST = "device.example.com";

	private static readonly DeviceTarget _linuxTarget = new(HOST);

	private static readonly string[] _boundedTagKeys = ["device.type", "outcome"];

	private readonly ManualTimeProvider _time = new();

	private readonly TestMeterFactory _meters = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}

		_meters.Dispose();
	}

	private sealed record Harness(
		NetTillerClient Client,
		ScriptedDeviceFarm Farm,
		NetTillerOptions Options,
		InProcessDeviceLeaseCoordinator Leases,
		CapturingLogger Logger,
		MeasurementRecorder Recorder,
		ManualTimeProvider Time);

	private Harness CreateHarness(
		Action<NetTillerOptions>? configure = null,
		IDeviceCredentialProvider? provider = null,
		ICliOutputParser? parser = null,
		IDeviceSessionFactory? factory = null,
		ScriptedDeviceFarm? farm = null,
		DeviceDriverRegistry? registry = null)
	{
		NetTillerOptions options = new()
		{
			DeviceType = "linux",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			SessionAcquireTimeout = TimeSpan.FromSeconds(5),
		};
		configure?.Invoke(options);

		ScriptedDeviceFarm scriptedFarm = farm ?? new ScriptedDeviceFarm(_time);
		InProcessDeviceLeaseCoordinator leases = new(_time);
		NetTillerTelemetry telemetry = new(_meters, _time);
		MeasurementRecorder recorder = new(_meters.Meters[0]);
		_disposables.Add(recorder);
		CapturingLogger logger = new();

		DeviceDriverRegistry drivers = registry ?? AllDrivers.Registry;
		NetTillerClient client = new(options, serviceKey: null, drivers, factory ?? scriptedFarm.Factory, leases, new IdleSessionRegistry(), telemetry, _time, new SignatureDeviceTypeDetector(drivers, _time), HostNormalizer.Instance, SingleAttemptConnectRetryPolicy.Instance, filters: null, logger, parser, provider, transport: TransportDescriptor.ForSshLike());
		_disposables.Add(client);
		return new Harness(client, scriptedFarm, options, leases, logger, recorder, _time);
	}


	#region SendCommandAsync

	/// <summary>
	/// Verifies that a command runs on the device, the output is returned, and the session and the gate slot are released.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnALinuxDevice_ReturnsTheOutputAndReleasesEverything()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"];

		// Act
		CommandResult result = await h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("uname -r", result.Command);
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Single(h.Farm.Factory.Connections);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the resolved connection carries the target, the options, and the runtime services.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ConnectsWithTheResolvedOptionsAndServices()
	{
		// Arrange
		FakeOutputParser parser = new();
		Harness h = CreateHarness(o =>
		{
			o.Port = 2200;
			o.ReadTimeout = TimeSpan.FromSeconds(11);
		}, parser: parser);

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, 2222), "uname -r", cancellationToken: Ct);

		// Assert
		DeviceConnectionOptions connection = Assert.Single(h.Farm.Factory.Connections);
		Assert.Equal(HOST, connection.Host);
		Assert.Equal(2222, connection.Port);
		Assert.Equal("netops", connection.Username);
		Assert.Equal(TimeSpan.FromSeconds(11), connection.ReadTimeout);
		Assert.Same(parser, connection.OutputParser);
		Assert.Same(_time, connection.TimeProvider);
		Assert.NotNull(connection.DriverRegistry);
		Assert.NotNull(connection.Logger);
	}

	/// <summary>
	/// Verifies that command options reach the session: parsing is requested and the parser returns records.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithParseOutput_UsesTheConfiguredParser()
	{
		// Arrange
		FakeOutputParser parser = new();
		Harness h = CreateHarness(parser: parser);
		h.Farm.ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"];

		// Act
		CommandResult result = await h.Client.SendCommandAsync(_linuxTarget, "uname -r", new CommandOptions { ParseOutput = true }, Ct);

		// Assert
		Assert.NotNull(result.Parsed);
		Assert.Equal("uname -r", parser.LastCommand);
	}

	/// <summary>
	/// Verifies that a pre-cancelled token fails before anything is resolved or connected.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithCancelledToken_ThrowsWithoutConnecting()
	{
		// Arrange
		Harness h = CreateHarness();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: cancellation.Token));
		Assert.Empty(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that cancelling while the connection is being opened propagates the cancellation, frees the slot, and is not counted as an error log.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenCancelledWhileConnecting_PropagatesAndFreesTheSlot()
	{
		// Arrange
		BlockingSessionFactory blocking = new();
		Harness h = CreateHarness(factory: blocking);
		using CancellationTokenSource cancellation = new();
		Task<CommandResult> call = h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: cancellation.Token);
		await blocking.Started.Task;

		// Act
		await cancellation.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		Assert.Equal("canceled", Assert.Single(h.Recorder.Of("nettiller.session.connect.failures")).Tags["outcome"]);
	}

	/// <summary>
	/// Verifies argument validation of the command operations; the null checks of <c>GetConfigAsync</c> are with the rows of the configuration retrieval.
	/// </summary>
	[Fact]
	public async Task CommandOperations_WithNullArguments_ThrowArgumentNullException()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.SendCommandAsync(null!, "x", cancellationToken: Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.SendCommandAsync(_linuxTarget, null!, cancellationToken: Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.SendCommandsAsync(_linuxTarget, null!, cancellationToken: Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.TestConnectionAsync(null!, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => h.Client.ExecuteAsync<int>(_linuxTarget, null!, Ct));
	}

	#endregion

	#region SendCommandsAsync

	/// <summary>
	/// Verifies that several commands share one connection and return one result each, in order.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_RunsAllCommandsOverOneConnectionInOrder()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["hostname"] = ["linux01"];
		};

		// Act
		IReadOnlyList<CommandResult> results = await h.Client.SendCommandsAsync(_linuxTarget, ["uname -r", "hostname"], cancellationToken: Ct);

		// Assert
		Assert.Equal(["6.8.0-generic", "linux01"], results.Select(static r => r.Output));
		Assert.Equal(["uname -r", "hostname"], results.Select(static r => r.Command));
		Assert.Single(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that an empty command list returns an empty result without connecting.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithNoCommands_ReturnsEmptyWithoutConnecting()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		IReadOnlyList<CommandResult> results = await h.Client.SendCommandsAsync(_linuxTarget, [], cancellationToken: Ct);

		// Assert
		Assert.Empty(results);
		Assert.Empty(h.Farm.Factory.Connections);
	}

	#endregion

	#region ExecuteAsync

	/// <summary>
	/// Verifies that a multi-step operation shares one connection and one gate slot and its result is returned.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_RunsTheOperationOverOneConnection()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["hostname"] = ["linux01"];
		};

		// Act
		string combined = await h.Client.ExecuteAsync(
			_linuxTarget,
			async (session, token) =>
			{
				CommandResult kernel = await session.SendCommandAsync("uname -r", null, token);
				CommandResult host = await session.SendCommandAsync("hostname", null, token);
				return $"{host.Output}/{kernel.Output}/{h.Leases.TrackedKeyCount}";
			},
			Ct);

		// Assert
		Assert.Equal("linux01/6.8.0-generic/1", combined);
		Assert.Single(h.Farm.Factory.Connections);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that an exception thrown by the operation propagates unchanged after the session is disposed and the slot is released.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationThrows_PropagatesAndDisposesTheSession()
	{
		// Arrange
		Harness h = CreateHarness();
		InvalidOperationException failure = new("operation failed");

		// Act
		InvalidOperationException caught = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Client.ExecuteAsync<int>(_linuxTarget, (_, _) => throw failure, Ct));

		// Assert
		Assert.Same(failure, caught);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
		Assert.Equal("error", Assert.Single(h.Recorder.Of("nettiller.command.failures")).Tags["outcome"]);
	}

	/// <summary>
	/// Verifies that the operation receives the caller's cancellation token and cancelling it ends the operation.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheCallerCancelsDuringTheOperation_PropagatesCancellationAndDisposes()
	{
		// Arrange
		Harness h = CreateHarness();
		using CancellationTokenSource cancellation = new();
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> call = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, token) =>
			{
				started.SetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token);
				return 0;
			},
			cancellation.Token);
		await started.Task;

		// Act
		await cancellation.CancelAsync();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
		Assert.True(h.Farm.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	#endregion

	#region TransferFileAsync

	/// <summary>
	/// Verifies that a malformed transfer request (a download without a local path) is rejected before anything is opened;
	/// the transfer itself is covered by <c>NetTillerClientTransferTests</c>.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithAMalformedRequest_ThrowsBeforeConnecting()
	{
		// Arrange
		Harness h = CreateHarness();
		FileTransferRequest request = new() { Direction = FileTransferDirection.Get, RemotePath = "flash:/image.bin" };

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentException>(() => h.Client.TransferFileAsync(_linuxTarget, request, Ct));
		Assert.Empty(h.Farm.Factory.Connections);
	}

	#endregion

	#region Credential resolution

	/// <summary>
	/// Verifies the precedence end to end: target credentials win over the provider, which wins over the options.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ResolvesCredentialsWithTargetOverProviderOverOptions()
	{
		// Arrange
		RecordingCredentialProvider provider = new(new DeviceCredentials("vault-user", "vault-password"));
		Harness h = CreateHarness(provider: provider);

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, Credentials: new DeviceCredentials("caller", "caller-password")), "uname -r", cancellationToken: Ct);
		await h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);
		Harness withoutProviderResult = CreateHarness(provider: new RecordingCredentialProvider(null));
		await withoutProviderResult.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("caller", h.Farm.Factory.Connections[0].Username);
		Assert.Equal("caller-password", h.Farm.Factory.Connections[0].Password);
		Assert.Equal("vault-user", h.Farm.Factory.Connections[1].Username);
		Assert.Equal("vault-password", h.Farm.Factory.Connections[1].Password);
		Assert.Equal("netops", withoutProviderResult.Farm.Factory.Connections[0].Username);
		Assert.Equal(TestSessions.PASSWORD, withoutProviderResult.Farm.Factory.Connections[0].Password);
	}

	/// <summary>
	/// Verifies that the provider is not consulted when the target carries its own credentials, and is asked about the addressed target otherwise.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ConsultsTheProviderOnlyWhenTheTargetHasNoCredentials()
	{
		// Arrange
		RecordingCredentialProvider provider = new(new DeviceCredentials("vault-user", "vault-password"));
		Harness h = CreateHarness(provider: provider);
		DeviceTarget addressed = new(HOST, Name: "sw01");

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, Credentials: new DeviceCredentials("caller", "pw")), "uname -r", cancellationToken: Ct);
		await h.Client.SendCommandAsync(addressed, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(addressed, Assert.Single(provider.Requests));
	}

	/// <summary>
	/// Verifies that configuration problems throw before the gate is taken or a connection is attempted.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithConfigurationProblems_ThrowsBeforeConnecting()
	{
		// Arrange
		Harness noHost = CreateHarness();
		Harness noCredentials = CreateHarness(o => o.Password = null);
		Harness badType = CreateHarness();

		// Act & Assert
		await Assert.ThrowsAsync<DeviceConnectionException>(() => noHost.Client.SendCommandAsync(new DeviceTarget(" "), "x", cancellationToken: Ct));
		await Assert.ThrowsAsync<DeviceAuthenticationException>(() => noCredentials.Client.SendCommandAsync(_linuxTarget, "x", cancellationToken: Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => badType.Client.SendCommandAsync(new DeviceTarget(HOST, DeviceType: "nope"), "x", cancellationToken: Ct));
		Assert.Empty(noHost.Farm.Factory.Connections);
		Assert.Empty(noCredentials.Farm.Factory.Connections);
		Assert.Empty(badType.Farm.Factory.Connections);
		Assert.Empty(noHost.Recorder.Measurements);
	}

	#endregion

	private sealed class FakeOutputParser : ICliOutputParser
	{
		public string? LastCommand { get; private set; }

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			LastCommand = command;
			return new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>())]);
		}
	}

	private sealed class ThrowingCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			throw new TimeoutException("vault unavailable");
	}

	private sealed class BlockingSessionFactory : IDeviceSessionFactory
	{
		public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			Started.SetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			throw new InvalidOperationException("unreachable");
		}
	}

	private sealed class DetailedSessionFactory(ManualTimeProvider time, DeviceConnectionDetails details) : IDeviceSessionFactory
	{
		private readonly DeviceSessionFactory _inner = new([new ScriptedTransportFactory(TestProtocols.SSH, time) { Details = details }]);

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => _inner.ConnectAsync(options, cancellationToken);
	}
}
