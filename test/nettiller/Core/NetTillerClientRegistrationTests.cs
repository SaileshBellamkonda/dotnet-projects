// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what <c>AddNetTiller</c> registers for the client pipeline: the shared services, the transports of a credential domain, the operation filters, and that credential domains stay separate where they must and
/// share the one limit per device where they should.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientRegistrationTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static readonly DeviceTarget _target = new("device.example.com");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private readonly TelemetryMeterFactory _meters = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private ServiceProvider Build(Action<IServiceCollection> register, params (string Key, string Value)[] configuration)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuration.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build());
		register(services);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ScriptedTransportFactory Scripted(string name = "ssh") => new(name, _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
	};

	private static void Domain(NetTillerOptions options, string user)
	{
		options.DeviceType = "linux";
		options.Username = user;
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;

		// A busy device fails at once: nothing advances the fake clock that a wait would be measured on.
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	#region Shared services

	/// <summary>
	/// Verifies that one registration provides every service the pipeline needs, that the client is the pipeline client, and that the services shared by all clients are singletons.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersThePipelineServices()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTiller(static o => Domain(o, "netops")));

		// Act
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Assert
		Assert.IsType<NetTillerClient>(client);
		Assert.Same(client, provider.GetRequiredService<INetTillerClient>());
		Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Same(provider.GetRequiredService<IDeviceLeaseCoordinator>(), provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.IsType<DeviceSessionFactory>(provider.GetRequiredService<IDeviceSessionFactory>());
		NetTillerTelemetry telemetry = provider.GetRequiredService<NetTillerTelemetry>();
		Assert.Same(telemetry, provider.GetRequiredService<NetTillerTelemetry>());
		Assert.Same(telemetry.Health, provider.GetRequiredService<NetTillerHealth>());
		Assert.Same(provider.GetRequiredService<DeviceDriverRegistry>(), provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.Equal(DeviceDriverRegistry.Default.DeviceTypes, provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);
		Assert.Same(_time, provider.GetRequiredService<TimeProvider>());
	}

	/// <summary>
	/// Verifies that the instruments of the client are created by the meter factory of the host, so a host that listens to its own factory sees them.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_PublishesTheInstrumentsOnTheMeterFactoryOfTheHost()
	{
		// Arrange
		using MeterObservation observation = MeterObservation.Of(_meters);
		ScriptedTransportFactory ssh = Scripted();
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh));

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_RUNS));
		Assert.Single(observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
	}

	/// <summary>
	/// Verifies that registering NetTiller again, for the same domain or another, adds no second copy of a shared service.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwice_RegistersEachSharedServiceOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab");

		// Assert
		foreach (Type serviceType in (Type[])[typeof(IDeviceLeaseCoordinator), typeof(NetTillerTelemetry), typeof(NetTillerMetrics), typeof(NetTillerHealth), typeof(DeviceDriverRegistry), typeof(IDeviceSessionFactory), typeof(TimeProvider)])
		{
			Assert.Single(services, descriptor => descriptor.ServiceType == serviceType && !descriptor.IsKeyedService);
		}

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(INetTillerClient) && !descriptor.IsKeyedService);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(INetTillerClient) && descriptor.IsKeyedService);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceSessionFactory) && descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that a coordinator the application registered before <c>AddNetTiller</c> is the one the client uses.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_KeepsACoordinatorTheApplicationRegistered()
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ScriptedTransportFactory ssh = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<IDeviceLeaseCoordinator>(coordinator);
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		});

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(1, coordinator.Acquisitions);
	}

	#endregion

	#region Both overloads

	/// <summary>
	/// Verifies that every combination of overload and service key yields a client that reaches the transport of its own domain with the options of its own domain.
	/// </summary>
	/// <param name="keyed">Whether the registration has a service key.</param>
	/// <param name="fromConfiguration">Whether the options come from a configuration section.</param>
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public async Task AddNetTiller_BothOverloads_ReachTheTransportOfTheirDomain(bool keyed, bool fromConfiguration)
	{
		// Arrange
		string? key = keyed ? "lab" : null;
		ScriptedTransportFactory ssh = Scripted();
		using ServiceProvider provider = Build(
			services =>
			{
				INetTillerBuilder builder = fromConfiguration
					? services.AddNetTillerWithDefaultDrivers("NetTiller", key)
					: services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "configured-user"), key);
				_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
			},
			("NetTiller:DeviceType", "linux"),
			("NetTiller:Username", "configured-user"),
			("NetTiller:Password", TestSessions.PASSWORD));
		INetTillerClient client = keyed ? provider.GetRequiredKeyedService<INetTillerClient>("lab") : provider.GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal("configured-user", Assert.Single(ssh.Requests).Username);
	}

	#endregion

	#region Transports

	/// <summary>
	/// Verifies that a transport selected with <c>UseCustomProtocol</c> after the SSH package replaces it, because a credential domain has one session protocol and the last selection wins.
	/// </summary>
	[Fact]
	public async Task UseCustomProtocol_AfterUseSshProtocol_ReplacesTheSshTransport()
	{
		// Arrange
		ScriptedTransportFactory replacement = Scripted();
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops")).UseSshProtocol().UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), replacement));

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Single(replacement.Requests);
	}

	/// <summary>
	/// Verifies that a factory whose own name differs from the name it is registered under serves the registered name.
	/// </summary>
	[Fact]
	public async Task UseCustomProtocol_RegistersAFactoryUnderTheNameGiven()
	{
		// Arrange
		ScriptedTransportFactory ownName = Scripted("something-else");
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ownName));

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(ownName.Requests);
	}

	/// <summary>
	/// Verifies the argument checks of <c>UseCustomProtocol</c>, for the factory overload and the overload that creates the factory from the container: a missing receiver, owner, descriptor or factory, and a blank owner.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_ChecksItsArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();
		ScriptedTransportFactory factory = Scripted();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseCustomProtocol(null!, OWNER, TransportDescriptor.ForSshLike(), factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), (IDeviceTransportFactory)null!));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), (Func<IServiceProvider, IDeviceTransportFactory>)null!));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(null!, TransportDescriptor.ForSshLike(), factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, null!, factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, null!, _ => factory));
		_ = Assert.Throws<ArgumentException>(() => builder.UseCustomProtocol("  ", TransportDescriptor.ForSshLike(), factory));
		_ = Assert.Throws<ArgumentException>(() => builder.UseCustomProtocol("  ", TransportDescriptor.ForSshLike(), _ => factory));
	}

	/// <summary>
	/// Verifies that without a session protocol the first device fails with the fixed message that points at the <c>Use...Protocol</c> verbs.
	/// </summary>
	[Fact]
	public async Task WithoutATransport_TheFirstCallFailsWithTheFixedMessage()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops")));

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(ProtocolSupport.NO_PROTOCOL, failure.Message);
	}

	/// <summary>
	/// Verifies that a transport of a name other than <c>ssh</c> and <c>telnet</c> is used with no option set, for the default domain and for a keyed one: selecting it with its verb is the consent.
	/// </summary>
	/// <param name="keyed">Whether the domain has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ACustomTransport_NeedsNoOptionToBeUsable(bool keyed)
	{
		// Arrange
		string? key = keyed ? "lab" : null;
		ScriptedTransportFactory acme = Scripted("acme");
		using ServiceProvider provider = Build(services => services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "netops"), key).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom("acme"), acme));
		IDeviceSessionFactory resolved = keyed ? provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab") : provider.GetRequiredService<IDeviceSessionFactory>();
		DeviceSessionFactory sessions = Assert.IsType<DeviceSessionFactory>(resolved);
		TerminalSpec terminal = AllDrivers.Registry.Resolve("linux").Platform.Terminal;
		DeviceConnectionOptions connection = new() { Host = "device.example.com", Port = 22, DeviceType = "linux", Transport = TransportDescriptor.ForSshLike(), Username = "netops", Password = TestSessions.PASSWORD, TimeProvider = _time };

		// Act
		await using IDeviceTransport transport = await sessions.OpenTransportAsync("acme", terminal, connection, Ct);

		// Assert
		Assert.Single(acme.Requests);
	}

	#endregion

	#region Credential domains

	/// <summary>
	/// Verifies that credential domains do not leak into one another: each reaches only its own transport, with its own options and its own credential provider; and that a domain without a transport of its
	/// own does not borrow the one of the default domain.
	/// </summary>
	[Fact]
	public async Task CredentialDomains_KeepTheirTransportsOptionsAndCredentialsApart()
	{
		// Arrange
		ScriptedTransportFactory fallback = Scripted();
		ScriptedTransportFactory labTransport = Scripted();
		ScriptedTransportFactory prodTransport = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "default-user")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), fallback).UseCredentialProvider<DefaultCredentialProvider>();
			_ = services.AddNetTiller(static o => Domain(o, "lab-user"), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), labTransport);
			_ = services.AddNetTiller(static o => Domain(o, "prod-user"), "prod").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), prodTransport).UseCredentialProvider<ProdCredentialProvider>();
			_ = services.AddNetTiller(static o => Domain(o, "bare-user"), "bare");
		});

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("prod").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		DeviceUnsupportedException bare = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredKeyedService<INetTillerClient>("bare").SendCommandAsync(_target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal("provider-default-user", Assert.Single(fallback.Requests).Username);
		Assert.Equal("lab-user", Assert.Single(labTransport.Requests).Username);
		Assert.Equal("provider-prod-user", Assert.Single(prodTransport.Requests).Username);
		Assert.Equal(ProtocolSupport.NO_PROTOCOL, bare.Message);
	}

	/// <summary>
	/// Verifies that a session factory the application registered without a key serves every credential domain that has none of its own: the way a test double replaces the connection layer.
	/// </summary>
	[Fact]
	public async Task AnUnkeyedSessionFactory_ServesTheKeyedDomainsToo()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		ForwardingSessionFactory custom = new(new DeviceSessionFactory([ssh]));
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<IDeviceSessionFactory>(custom);
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "default-user")).UseSshLikeProtocol();
			_ = services.AddNetTiller(static o => Domain(o, "lab-user"), "lab").UseSshLikeProtocol();
		});

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(custom, provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab"));
		Assert.Equal("lab-user", Assert.Single(ssh.Requests).Username);
	}

	/// <summary>
	/// Verifies that the credential domains share the limit of a device, because the limit protects the lines of the device and not the credentials: while one domain holds the only session to a device, another
	/// domain that reaches the same endpoint finds it busy.
	/// </summary>
	[Fact]
	public async Task CredentialDomains_ShareTheLimitOfADevice()
	{
		// Arrange
		ScriptedTransportFactory defaultSsh = Scripted();
		ScriptedTransportFactory labSsh = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "default-user")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), defaultSsh);
			_ = services.AddNetTiller(static o => Domain(o, "lab-user"), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), labSsh);
		});
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> holder = provider.GetRequiredService<INetTillerClient>().ExecuteAsync(_target, async (_, _) =>
		{
			entered.SetResult();
			await release.Task;
			return 1;
		}, Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		release.SetResult();
		_ = await holder;
		CommandResult after = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", after.Output);
		Assert.Single(defaultSsh.Requests);
		Assert.Single(labSsh.Requests);
	}

	#endregion

	#region Filters

	/// <summary>
	/// Verifies that filters registered through the builder and directly as services run for the clients of every credential domain, in registration order, and learn which domain the call belongs to.
	/// </summary>
	[Fact]
	public async Task OperationFilters_RunInRegistrationOrderForEveryDomain()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter direct = new("direct", events);
		ScriptedTransportFactory defaultSsh = Scripted();
		ScriptedTransportFactory labSsh = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton(events);
			_ = services.AddNetTillerWithDefaultDrivers(static o => Domain(o, "default-user")).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), defaultSsh).ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>());
			_ = services.AddNetTiller(static o => Domain(o, "lab-user"), "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), labSsh).ConfigureGovernance(static governance => governance.AddOperationFilter<SecondFilter>());
			_ = services.AddSingleton<INetTillerOperationFilter>(direct);
		});

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		string[] ordered = [.. events.Events.Where(static e => e.StartsWith("first", StringComparison.Ordinal) || e.StartsWith("second", StringComparison.Ordinal) || e.StartsWith("direct", StringComparison.Ordinal))];
		Assert.Equal(["first:before", "second:before", "direct:before", "direct:after", "first:before", "second:before", "direct:before", "direct:after"], ordered);
		Assert.Equal([null, "lab"], [.. direct.Contexts.Select(static context => context.CredentialDomain)]);
	}

	/// <summary>
	/// Verifies that adding the same filter implementation again, from the same builder or another, registers it once.
	/// </summary>
	[Fact]
	public void AddOperationFilter_TheSameFilterTwice_IsRegisteredOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>().AddOperationFilter<FirstFilter>());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddOperationFilter<FirstFilter>());

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(INetTillerOperationFilter));
	}

	#endregion

	private sealed class ForwardingSessionFactory(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => inner.ConnectAsync(options, cancellationToken);
	}

	private sealed class CountingCoordinator : IDeviceLeaseCoordinator
	{
		private int _acquisitions;

		public int Acquisitions => Volatile.Read(ref _acquisitions);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _acquisitions);
			return ValueTask.FromResult(new DeviceLease(request.Key, 1, 1, static () => ValueTask.CompletedTask));
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class DefaultCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("provider-default-user", TestSessions.PASSWORD));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class ProdCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("provider-prod-user", TestSessions.PASSWORD));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class FirstFilter(EventLog events) : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			events.Add("first:before");
			return continuation(cancellationToken);
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class SecondFilter(EventLog events) : INetTillerOperationFilter
	{
		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			events.Add("second:before");
			return continuation(cancellationToken);
		}
	}
}
