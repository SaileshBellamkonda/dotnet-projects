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
		NetTillerClient client = new(options, serviceKey: null, drivers, factory ?? scriptedFarm.Factory, leases, telemetry, _time, new SignatureDeviceTypeDetector(drivers, _time), HostNormalizer.Instance, SingleAttemptConnectRetryPolicy.Instance, filters: null, logger, parser, provider, transport: TransportDescriptor.ForSshLike());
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

	#region TestConnectionAsync

	/// <summary>
	/// Verifies that connection details from the transport (server version, host key) are copied into the probe result.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_CopiesTheConnectionDetailsOfTheSession()
	{
		// Arrange
		DetailedSessionFactory factory = new(_time, new DeviceConnectionDetails
		{
			ServerVersion = "SSH-2.0-OpenSSH_9.6",
			HostKeyName = "ssh-ed25519",
			HostKeyFingerprintSha256 = "3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ",
		});
		Harness h = CreateHarness(factory: factory);

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.Equal("SSH-2.0-OpenSSH_9.6", result.ServerVersion);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that failures while connecting are reported in the result with a category and a message, never thrown.
	/// </summary>
	/// <param name="failureType">The failure the factory throws.</param>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException))]
	[InlineData(typeof(DeviceConnectionException))]
	[InlineData(typeof(DeviceConnectTimeoutException))]
	[InlineData(typeof(DeviceBusyException))]
	[InlineData(typeof(DeviceReadTimeoutException))]
	[InlineData(typeof(DevicePromptNotFoundException))]
	public async Task TestConnectionAsync_WhenConnectingFails_ReportsTheFailureInTheResult(Type failureType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failureType);
		Harness h = CreateHarness();
		Exception failure = (Exception)Activator.CreateInstance(failureType, "the device said no")!;
		h.Farm.Factory.FailNextConnect(failure);

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(failureType.Name, result.ErrorKind);
		Assert.Equal("the device said no", result.Error);
		Assert.Equal(HOST, result.Host);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a rejected host key reports the fingerprint the device presented so it can be configured.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheHostKeyIsRejected_ReportsThePresentedFingerprint()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new DeviceHostKeyException("SSH host key verification failed for 'device.example.com'.")
		{
			HostKeyName = "ssh-ed25519",
			PresentedFingerprintSha256 = "3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ",
		});

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(DeviceHostKeyException), result.ErrorKind);
		Assert.Equal("ssh-ed25519", result.HostKeyName);
		Assert.Equal("3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ", result.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies that a failure that is not a NetTiller error is reported by type only, without its message.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAnIOFailure_ReportsTheTypeOnly()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new IOException("raw socket text with 10.1.2.3"));

		// Act
		DeviceProbeResult result = await h.Client.TestConnectionAsync(_linuxTarget, Ct);

		// Assert
		Assert.False(result.Connected);
		Assert.Equal(nameof(IOException), result.ErrorKind);
		Assert.DoesNotContain("10.1.2.3", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that configuration problems still throw from a probe (they are not connection failures).
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAConfigurationProblem_Throws()
	{
		// Arrange
		Harness h = CreateHarness(o => o.Password = null);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceAuthenticationException>(() => h.Client.TestConnectionAsync(_linuxTarget, Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.TestConnectionAsync(new DeviceTarget(HOST, DeviceType: "nope"), Ct));
		Assert.Empty(h.Farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that a probe failure that is not a connection failure (an unexpected exception type) is not swallowed.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WithAnUnexpectedException_Propagates()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new InvalidOperationException("bug"));

		// Act & Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => h.Client.TestConnectionAsync(_linuxTarget, Ct));
	}

	/// <summary>
	/// Verifies that cancelling a probe propagates instead of being reported as a failed connection.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenCancelled_ThrowsOperationCanceledException()
	{
		// Arrange
		Harness h = CreateHarness();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Client.TestConnectionAsync(_linuxTarget, cancellation.Token));
	}

	#endregion

	#region Concurrency gate

	/// <summary>
	/// Verifies that a second operation on the same device waits for the first to finish and then runs.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnABusyDevice_WaitsForTheRunningOperation()
	{
		// Arrange
		Harness h = CreateHarness();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;

		// Act
		Task<CommandResult> second = h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);
		await Task.Yield();
		bool connectedWhileBusy = h.Farm.Factory.Connections.Count > 1;
		release.SetResult();
		await first;
		await second;

		// Assert
		Assert.False(connectedWhileBusy);
		Assert.Equal(2, h.Farm.Factory.Connections.Count);
	}

	/// <summary>
	/// Verifies that the acquire timeout, measured by the time provider, turns into a busy error and the failed attempt is counted.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDeviceStaysBusy_ThrowsDeviceBusyExceptionAfterTheAcquireTimeout()
	{
		// Arrange
		Harness h = CreateHarness(o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(3));
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;
		Task<CommandResult> second = h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);
		await Task.Yield();

		// Act
		_time.Advance(TimeSpan.FromSeconds(3));

		// Assert
		await Assert.ThrowsAsync<DeviceBusyException>(() => second);
		release.SetResult();
		await first;
		Assert.Equal("busy", Assert.Single(h.Recorder.Of("nettiller.session.connect.failures")).Tags["outcome"]);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the gate is per device: an operation on another host is not blocked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnAnotherDevice_IsNotBlocked()
	{
		// Arrange
		Harness h = CreateHarness();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> first = h.Client.ExecuteAsync(
			_linuxTarget,
			async (_, _) =>
			{
				started.SetResult();
				await release.Task;
				return 1;
			},
			Ct);
		await started.Task;

		// Act
		CommandResult other = await h.Client.SendCommandAsync(new DeviceTarget("other.example.com"), "uname -r", cancellationToken: Ct);
		release.SetResult();
		await first;

		// Assert
		Assert.NotNull(other);
	}

	/// <summary>
	/// Verifies that a failed connection releases the gate so the next attempt is not blocked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenConnectingFails_ReleasesTheGate()
	{
		// Arrange
		Harness h = CreateHarness();
		h.Farm.Factory.FailNextConnect(new DeviceConnectionException("refused"));

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));
		CommandResult result = await h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.NotNull(result);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
	}

	#endregion

	#region Telemetry and logging

	/// <summary>
	/// Verifies the instruments of a successful operation and that the tags are bounded to the device type and the outcome.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_RecordsBoundedTelemetry()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		await h.Client.SendCommandAsync(new DeviceTarget(HOST, Name: "core-sw01"), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(h.Recorder.Of("nettiller.session.connect.attempts"));
		Assert.Single(h.Recorder.Of("nettiller.session.connect.duration"));
		Assert.Empty(h.Recorder.Of("nettiller.session.connect.failures"));
		Assert.Single(h.Recorder.Of("nettiller.command.runs"));
		Assert.Single(h.Recorder.Of("nettiller.command.duration"));
		Assert.Empty(h.Recorder.Of("nettiller.command.failures"));
		Assert.Equal("success", h.Recorder.Of("nettiller.command.duration")[0].Tags["outcome"]);
		Assert.All(h.Recorder.Measurements, static measurement =>
		{
			Assert.All(measurement.Tags.Keys, static key => Assert.Contains(key, _boundedTagKeys));
			Assert.Equal("linux", measurement.Tags["device.type"]);
			Assert.DoesNotContain(HOST, measurement.Tags.Values.Select(static value => value?.ToString()), StringComparer.Ordinal);
		});
	}

	/// <summary>
	/// Verifies that a failed connection is counted with its outcome, as a failed connect and a failed command (the call as a whole), and that the log names the host but carries no credentials. The failure
	/// is thrown to the caller, which owns reporting it, so the client logs it at Debug level only.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAuthenticationFails_CountsTheFailureAndLogsWithoutSecrets()
	{
		// Arrange
		Harness h = CreateHarness(o => o.PrivilegedModeSecret = "enable-secret-value");
		h.Farm.Factory.FailNextConnect(new DeviceAuthenticationException("Authentication to 'device.example.com:22' failed. Verify the configured credentials."));

		// Act
		await Assert.ThrowsAsync<DeviceAuthenticationException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));

		// Assert
		CapturedMeasurement failure = Assert.Single(h.Recorder.Of("nettiller.session.connect.failures"));
		Assert.Equal("auth", failure.Tags["outcome"]);
		CapturedMeasurement commandFailure = Assert.Single(h.Recorder.Of("nettiller.command.failures"));
		Assert.Equal("auth", commandFailure.Tags["outcome"]);
		Assert.Empty(h.Recorder.Of("nettiller.session.active"));
		Assert.All(h.Logger.Entries, static entry => Assert.Equal(LogLevel.Debug, entry.Level));
		Assert.Contains(h.Logger.Entries, static entry => entry.Message.Contains("device.example.com", StringComparison.Ordinal));
		Assert.DoesNotContain(TestSessions.PASSWORD, h.Logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("enable-secret-value", h.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of the operation on an open session is thrown to the caller and logged at Debug level only (the caller
	/// owns reporting it), naming the operation and the bounded outcome but not the message of an exception that may hold text of the device (the message of a NetTiller exception is fixed text and may be logged).
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationFails_LogsAtDebugLevelOnlyWithoutTheMessage()
	{
		// Arrange
		Harness h = CreateHarness();

		// Act
		await Assert.ThrowsAsync<IOException>(() => h.Client.ExecuteAsync<string>(
			_linuxTarget,
			(_, _) => throw new IOException("message-that-may-hold-device-output"),
			Ct));

		// Assert
		Assert.DoesNotContain(h.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
		CapturedLog log = Assert.Single(h.Logger.Entries, static entry => entry.Message.StartsWith("Operation command", StringComparison.Ordinal) && entry.Message.Contains("failed", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Debug, log.Level);
		Assert.Contains("Outcome=error", log.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("message-that-may-hold-device-output", h.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the outcome mapping covers every failure category with a fixed, bounded value.
	/// </summary>
	/// <param name="failureType">The failure type.</param>
	/// <param name="expected">The expected outcome tag value.</param>
	[Theory]
	[InlineData(typeof(DeviceAuthenticationException), "auth")]
	[InlineData(typeof(DeviceHostKeyException), "host_key")]
	[InlineData(typeof(DeviceConnectTimeoutException), "connect_timeout")]
	[InlineData(typeof(DeviceConnectionException), "connect")]
	[InlineData(typeof(DeviceBusyException), "busy")]
	[InlineData(typeof(DeviceReadTimeoutException), "read_timeout")]
	[InlineData(typeof(DeviceReadException), "nettiller")]
	[InlineData(typeof(DevicePromptNotFoundException), "prompt")]
	[InlineData(typeof(DeviceConfigException), "config")]
	[InlineData(typeof(DeviceCommitOutcomeUnknownException), "commit_unknown")]
	[InlineData(typeof(DeviceModeException), "mode")]
	[InlineData(typeof(DeviceUnsupportedException), "unsupported")]
	[InlineData(typeof(DeviceFileTransferException), "transfer")]
	[InlineData(typeof(NetTillerException), "nettiller")]
	[InlineData(typeof(OperationCanceledException), "canceled")]
	[InlineData(typeof(InvalidOperationException), "error")]
	public void OutcomeFor_MapsEveryFailureToABoundedValue(Type failureType, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(failureType);
		Exception failure = (Exception)Activator.CreateInstance(failureType)!;

		// Act
		string outcome = NetTillerTagValues.OutcomeOf(failure);

		// Assert
		Assert.Equal(expected, outcome);
		Assert.Equal("success", NetTillerTagValues.OutcomeOf(null));
	}

	#endregion

	#region Failure messages

	/// <summary>
	/// Verifies that a provider failure propagates unchanged and nothing is connected or held.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheCredentialProviderFails_PropagatesBeforeConnecting()
	{
		// Arrange
		Harness h = CreateHarness(provider: new ThrowingCredentialProvider());

		// Act & Assert
		await Assert.ThrowsAsync<TimeoutException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));
		Assert.Empty(h.Farm.Factory.Connections);
		Assert.Equal(0, h.Leases.TrackedKeyCount);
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

	#region Session log

	[GeneratedRegex(@"^\d{8}T\d{6}Z-[0-9a-f]{32}-1\.ndjson$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TranscriptFileName();

	/// <summary>
	/// Verifies that with a session log directory each session writes an NDJSON file named from the UTC time of the time provider and the identifier of the session (the name holds no device name), with secrets masked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASessionLogDirectory_WritesAMaskedTranscriptFile()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), $"nettiller-client-logs-{Guid.NewGuid():N}");
		try
		{
			Harness h = CreateHarness(o => o.SessionLogDirectory = directory);
			h.Farm.ConfigureLinux = static shell => shell.Outputs["echo secret"] = [$"leaked {TestSessions.PASSWORD} here"];

			// Act
			await h.Client.SendCommandAsync(new DeviceTarget(HOST, Name: "../core sw01"), "echo secret", cancellationToken: Ct);

			// Assert
			string file = Assert.Single(Directory.GetFiles(directory));
			Assert.Matches(TranscriptFileName(), Path.GetFileName(file));
			Assert.StartsWith("20260101T000000Z-", Path.GetFileName(file), StringComparison.Ordinal);
			Assert.DoesNotContain("sw01", Path.GetFileName(file), StringComparison.Ordinal);
			string transcript = await File.ReadAllTextAsync(file, Ct);
			Assert.Contains("leaked", transcript, StringComparison.Ordinal);
			Assert.DoesNotContain(TestSessions.PASSWORD, transcript, StringComparison.Ordinal);
			Assert.Contains("********", transcript, StringComparison.Ordinal);
		}
		finally
		{
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, recursive: true);
			}
		}
	}

	/// <summary>
	/// Verifies that a connection that fails leaves no session log file behind.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenConnectingFails_LeavesNoSessionLogFile()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), $"nettiller-client-logs-{Guid.NewGuid():N}");
		Harness h = CreateHarness(o => o.SessionLogDirectory = directory);
		h.Farm.Factory.FailNextConnect(new DeviceConnectionException("refused"));

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.False(Directory.Exists(directory));
	}

	#endregion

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
