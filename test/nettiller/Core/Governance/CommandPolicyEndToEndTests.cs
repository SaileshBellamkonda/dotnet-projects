// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// End-to-end tests of the command policies that <c>AddCommandPolicy</c> adds: through the container and the real client over a scripted device. They prove that the container hands the policies to
/// the client of every credential domain, that a denied command opens nothing and is audited as a denial, that the four members that send a command of the caller are checked, and that the other operations are not.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandPolicyEndToEndTests : IDisposable
{
	private const string HOST = "policy-device.example.test";

	private static readonly byte[] _payload = [1];

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly RecordingLeaseCoordinator _leases;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="CommandPolicyEndToEndTests"/> class.</summary>
	public CommandPolicyEndToEndTests()
	{
		_farm = new ScriptedDeviceFarm(_time)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
			ConfigureCisco = static device => device.ShowOutputs["show running-config"] = ["hostname router", "end"],
			CiscoStartsPrivileged = true,
		};
		_leases = new RecordingLeaseCoordinator(new InProcessDeviceLeaseCoordinator(_time));
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => new(HOST);

	private static DeviceTarget CiscoTarget => new(HOST, DeviceType: "cisco_ios");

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
		services.AddSingleton<IDeviceLeaseCoordinator>(_leases);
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
		options.SessionAcquireTimeout = TimeSpan.Zero;
	};

	private static string RefusalText(string code) => $"The request was refused by the command policy (reason code: {code}). Nothing was sent to the device.";

	/// <summary>
	/// Verifies that a policy added through the callback form reaches the real client: a denied command is refused with the fixed message, nothing is opened or leased, and the refusal is audited as a denial (the
	/// check is made before the pipeline, so the client writes the event itself), while an allowed command runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithACallbackPolicy_RefusesADeniedCommandBeforeAnythingHappens_AndRunsAnAllowedOne()
	{
		// Arrange
		RecordingAuditSink sink = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddAuditSink(sink).AddCommandPolicy(static o => o.DenyPatterns.Add("^reload")));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(Target, "reload in 5", cancellationToken: Ct));
		bool openedForTheRefusal = _farm.Factory.Connections.Count > 0 || _leases.Requests.Count > 0;
		CommandResult result = await client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		Assert.False(openedForTheRefusal);
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal([AuditOutcome.Denied, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal(["policy.denied", null], sink.Events.Select(static auditEvent => auditEvent.ReasonCode));
	}

	/// <summary>
	/// Verifies that the policies are shared by every credential domain: a policy added through a keyed builder denies a command of the default domain too, and one added through the default builder denies the keyed domain's.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Policies_AreSharedByEveryCredentialDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(static governance => governance.AddCommandPolicy(static o => o.DenyPatterns.Add("^reload")));
		ServiceProvider provider = Build(services);

		// Act
		DeviceUnsupportedException inDefault = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "reload", cancellationToken: Ct));
		DeviceUnsupportedException inLab = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target, "reload", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), inDefault.Message);
		Assert.Equal(RefusalText("policy.denied"), inLab.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that a policy added from the builder of each credential domain, with a new policy object each time, is asked once for an operation and not once for each domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Policy_AddedFromEveryDomain_IsAskedOncePerOperation()
	{
		// Arrange
		List<RecordingCommandPolicy> created = [];
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddCommandPolicy(New(created)));
		_ = services.AddNetTiller(Domain(), "lab").UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddCommandPolicy(New(created)));
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(1, created.Sum(static policy => policy.Evaluations.Count));
	}

	/// <summary>
	/// Verifies, through the container, which members the policy is asked about and with what: the four members that send a command of the caller (a command, a batch, configuration lines, and a configuration read with a command
	/// of the caller), each once, with its kind and its commands.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheMembersThatSendCommands_AreShownToThePolicy_WithTheirKindAndCommands()
	{
		// Arrange
		RecordingCommandPolicy spy = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddCommandPolicy(spy));
		INetTillerClient client = Build(services).GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);
		_ = await client.SendConfigAsync(CiscoTarget, ["interface Loopback1", "description x"], cancellationToken: Ct);
		_ = await client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "uname -r" }, Ct);

		// Assert
		Assert.Equal(
			["SendCommand:uname -r", "SendCommands:uname -r|uname -r", "SendConfig:interface Loopback1|description x", "GetConfig:uname -r"],
			[.. spy.Evaluations.Select(static evaluation => $"{evaluation.Kind}:{string.Join('|', evaluation.Commands)}")]);
	}

	/// <summary>
	/// Verifies that the operations that carry no command of the caller are not shown to the policy, through the container: a configuration read with the command of the platform, a caller-defined operation, a probe, a detection, a
	/// transfer and an open session. A policy that denies everything still lets them through; this is the documented limit of the policy, the same as that of the filters.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheOtherOperations_AreNotShownToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy spy = new() { Decision = CommandPolicyDecision.Deny() };
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain()).UseSshLikeProtocol().ConfigureGovernance(governance => governance.AddCommandPolicy(spy));
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.GetConfigAsync(CiscoTarget, ConfigSource.Running, Ct);
		_ = await client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
		_ = await client.TestConnectionAsync(Target, Ct);
		_ = await client.DetectDeviceTypeAsync(Target, cancellationToken: Ct);
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => client.TransferFileAsync(Target, new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/x", Content = _payload }, Ct));
		await using (DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(Target, cancellationToken: Ct))
		{
			Assert.NotNull(lease);
		}

		// Assert
		Assert.Empty(spy.Evaluations);
	}

	private static RecordingCommandPolicy New(List<RecordingCommandPolicy> created)
	{
		RecordingCommandPolicy policy = new();
		created.Add(policy);
		return policy;
	}
}
