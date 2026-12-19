// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// End-to-end tests of the audit sinks that <c>AddAuditSink</c> adds: through the container and the real client over a scripted device. They prove that every kind of operation writes exactly one
/// event, a failure, a cancellation and a refusal by another filter included, that the sinks are shared by every credential domain, and that the audit filter sits inside the telemetry filter and outside the operation filters.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditSinkEndToEndTests : IDisposable
{
	private const string HOST = "audit-device.example.test";

	private static readonly byte[] _payload = [1];

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="AuditSinkEndToEndTests"/> class.</summary>
	public AuditSinkEndToEndTests()
	{
		_farm = new ScriptedDeviceFarm(_time)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
	}

	/// <summary>Gets one row for each kind of operation that the client has a member for (the management kind is run by a later message protocol, not by the client).</summary>
	/// <value>The kinds.</value>
	public static TheoryData<DeviceOperationKind> Kinds => [.. Enum.GetValues<DeviceOperationKind>().Where(static kind => kind != DeviceOperationKind.Management)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => new(HOST);

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the test doubles.
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Action<NetTillerOptions> Domain() => static options =>
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = "login-pass-47110815";
		options.Port = 22;
	};

	private static async Task RunAsync(IServiceProvider provider, DeviceOperationKind kind, string? key = null)
	{
		INetTillerClient client = key is null ? provider.GetRequiredService<INetTillerClient>() : provider.GetRequiredKeyedService<INetTillerClient>(key);
		switch (kind)
		{
			case DeviceOperationKind.SendCommand:
				_ = await client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
				break;
			case DeviceOperationKind.SendCommands:
				_ = await client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);
				break;
			case DeviceOperationKind.SendConfig:
				_ = await client.SendConfigAsync(Target with { DeviceType = "cisco_ios" }, ["interface Loopback1"], cancellationToken: Ct);
				break;
			case DeviceOperationKind.GetConfig:
				_ = await client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "uname -r" }, Ct);
				break;
			case DeviceOperationKind.TransferFile:
				_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => client.TransferFileAsync(Target, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/x", Content = _payload }, Ct));
				break;
			case DeviceOperationKind.TestConnection:
				_ = await client.TestConnectionAsync(Target, Ct);
				break;
			case DeviceOperationKind.Execute:
				_ = await client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
				break;
			case DeviceOperationKind.DetectDeviceType:
				_ = await client.DetectDeviceTypeAsync(Target, cancellationToken: Ct);
				break;
			case DeviceOperationKind.Open:
				await using (DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(Target, cancellationToken: Ct))
				{
					Assert.NotNull(lease);
				}

				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(kind));
		}
	}

	/// <summary>
	/// Verifies, for every kind of operation of the client, that the real client writes exactly one event to a sink that was added: the kind, the device and the way to it, the domain, and the outcome.
	/// </summary>
	/// <param name="kind">The kind of operation.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Kinds))]
	public async Task EveryKindOfOperation_WritesExactlyOneEvent(DeviceOperationKind kind)
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		ServiceProvider provider = Build(services);
		_farm.CiscoStartsPrivileged = true;

		// Act
		await RunAsync(provider, kind);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(kind, auditEvent.Kind);
		Assert.Equal(HOST, auditEvent.Host);
		Assert.Equal(22, auditEvent.Port);
		Assert.Equal(kind switch { DeviceOperationKind.SendConfig => "cisco_ios", DeviceOperationKind.DetectDeviceType => "generic", _ => "linux" }, auditEvent.DeviceType);
		Assert.Equal($"{HOST}:22", auditEvent.Identity);
		Assert.Null(auditEvent.CredentialDomain);
		Assert.Equal(kind == DeviceOperationKind.TransferFile ? AuditOutcome.Failed : AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal(kind == DeviceOperationKind.TransferFile ? NetTillerFailureKind.Unsupported : null, auditEvent.FailureKind);
	}

	/// <summary>
	/// Verifies that a configuration read with a command of the caller is recorded as a write, because the command can do anything, and that a read with the command of the platform states no access.
	/// </summary>
	/// <param name="command">The command that the caller chose, or <see langword="null"/> for the command of the platform.</param>
	/// <param name="expected">The access of the event.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show clock", DeviceOperationAccess.Write)]
	[InlineData(null, null)]
	public async Task GetConfigAsync_RecordsTheAccessOfTheCommandThatRuns(string? command, DeviceOperationAccess? expected)
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();
		DeviceTarget target = Target with { DeviceType = "cisco_ios" };
		_farm.CiscoStartsPrivileged = true;

		// Act. The answer of the scripted device does not matter, because the event is written whether the read succeeds or not.
		_ = await Record.ExceptionAsync(() => command is null
			? client.GetConfigAsync(target, ConfigSource.Running, Ct)
			: client.GetConfigAsync(target, ConfigSource.Running, new ConfigRetrievalOptions { Command = command }, Ct));

		// Assert
		Assert.Equal(expected, Assert.Single(sink.Events).Access);
	}

	/// <summary>
	/// Verifies the fields of the event of a command: the number of commands, the transport and the identity of a target with a device key.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WritesTheNumberOfCommandsAndTheTransport()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandsAsync(new DeviceTarget(HOST, Port: 2200, DeviceKey: "cmdb-9"), ["uname -r", "uname -r", "uname -r"], cancellationToken: Ct);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(3, auditEvent.CommandCount);
		Assert.Equal(2200, auditEvent.Port);
		Assert.Equal("cmdb-9", auditEvent.Identity);
		Assert.Equal("ssh", auditEvent.TransportName);
	}

	/// <summary>
	/// Verifies that a failure of the connection writes one event with the classification of the failure and no text of it, and reaches the caller unchanged.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheConnectionFails_WritesOneFailedEventWithTheClassification()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();
		_farm.Factory.FailNextConnect(new DeviceConnectionException("refused by 10.9.8.7"));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, auditEvent.FailureKind);
		Assert.DoesNotContain("10.9.8.7", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a probe that finds the device unreachable, which the client reports as data, is audited as the failure it is.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenTheDeviceIsUnreachable_WritesOneFailedEvent_AlthoughTheCallReturnsData()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();
		_farm.Factory.FailNextConnect(new DeviceConnectionException("refused"));

		// Act
		DeviceProbeResult result = await client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(result.Connected);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.TestConnection, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.ConnectFailed, auditEvent.FailureKind);
	}

	/// <summary>
	/// Verifies that an operation that the caller cancels writes one event, and that the cancellation reaches the caller.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheCallerCancels_WritesOneEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();
		using CancellationTokenSource cancel = new();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ExecuteAsync<int>(
			Target,
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return 1;
			},
			cancel.Token));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.Execute, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
	}

	/// <summary>
	/// Verifies that an operation that an operation filter refuses writes one event, since the audit filter sits outside the operation filters, and that the refusal reaches the caller.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAnOperationFilterRefuses_WritesOneEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink).AddOperationFilter<RefusingFilter>());
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Null(auditEvent.FailureKind);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies the position of the audit filter: it runs outside the operation filters (the event is written after an operation filter has finished) and inside the telemetry filter (the span of the operation is still current).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_RunsTheAuditFilterOutsideTheOperationFilters_AndInsideTheTelemetryFilter()
	{
		// Arrange
		EventLog log = new();
		using SpanCapture spans = SpanCapture.ForHost(HOST);
		ServiceCollection services = NewServices();
		_ = services.AddSingleton(log);
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(new LoggingSink(log)).AddOperationFilter<LoggingFilter>());
		ServiceProvider provider = Build(services);
		LoggingSink sink = (LoggingSink)provider.GetServices<IAuditSink>().Single();

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(["filter:before", "filter:after", "audit"], log.Events);
		Assert.Equal(NetTillerTelemetryNames.SPAN_COMMAND, Assert.Single(sink.Activities));
		Assert.Contains(spans.Spans, static span => span.OperationName == NetTillerTelemetryNames.SPAN_COMMAND);
	}

	/// <summary>
	/// Verifies that the sinks are shared by every credential domain: a sink added through a keyed builder receives the events of the default domain too, each with the service key of its domain.
	/// </summary>
	[Fact]
	public async Task AuditSinks_AreSharedByEveryCredentialDomain()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink));
		ServiceProvider provider = Build(services);

		// Act
		await RunAsync(provider, DeviceOperationKind.SendCommand);
		await RunAsync(provider, DeviceOperationKind.SendCommand, "lab");

		// Assert
		Assert.Equal([null, "lab"], sink.Events.Select(static auditEvent => auditEvent.CredentialDomain));
	}

	/// <summary>
	/// Verifies that a sink added from the builder of each credential domain, with a new sink object each time, writes one event for an operation and not one for each domain.
	/// </summary>
	[Fact]
	public async Task AuditSink_AddedFromEveryDomain_WritesOneEventPerOperation()
	{
		// Arrange
		List<RecordingAuditSink> created = [];
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(New(created)));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(New(created)));
		ServiceProvider provider = Build(services);

		// Act
		await RunAsync(provider, DeviceOperationKind.SendCommand, "lab");

		// Assert
		Assert.Equal(1, created.Sum(static sink => sink.Events.Count));
	}

	/// <summary>
	/// Verifies that every sink gets the event, in registration order, and that a sink that throws changes neither the result nor what the next sink receives.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_GivesEverySinkTheEvent_InOrder_AndASinkThatThrowsChangesNothing()
	{
		// Arrange
		EventLog log = new();
		ThrowingSink first = new() { Log = log, Name = "first", ThrowsSynchronously = new IOException("sink") };
		LoggingSink second = new(log);
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(first).AddAuditSink(second));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(["first", "audit"], log.Events);
		Assert.Single(second.Events);
	}

	private static RecordingAuditSink New(List<RecordingAuditSink> created)
	{
		RecordingAuditSink sink = new();
		created.Add(sink);
		return sink;
	}

	private sealed class ThrowingSink : RecordingAuditSink;

	private sealed class LoggingSink : RecordingAuditSink
	{
		public LoggingSink(EventLog log)
		{
			Log = log;
			Name = "audit";
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class RefusingFilter : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("Changes are allowed from 02:00 to 04:00 UTC only.");
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class LoggingFilter(EventLog log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add("filter:before");
			try
			{
				return await continuation(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				log.Add("filter:after");
			}
		}
	}
}
