// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The tests of the fault-injection decorator that concern the container: the verb that puts the faults in front of the transport of a credential domain, how it composes with the recording decorator, and what it leaves alone.
/// </summary>
public sealed partial class FaultInjectingTransportTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private const string EXPIRED_QUESTION = "WARNING: Your password has expired.\r\nYou must change your password now and log in again!\r\nChanging password for user.\r\nCurrent password: ";

	// The recording of the one session of a host: the host is disposed first, which completes the recording.
	private async Task<SessionRecording> RecordingOfAsync(ServiceProvider provider)
	{
		await provider.DisposeAsync();
		return await TranscriptReader.ReadFilesAsync(Directory.GetFiles(Path.Combine(_directory, "recordings"), "*.ndjson"), Ct);
	}

	private static string[] Texts(SessionRecording recording, TranscriptDirection direction) =>
		[.. recording.Entries.Where(entry => entry.Direction == direction).Select(static entry => entry.Text!)];

	private static async Task<TimeSpan> ElapsedAsync(INetTillerClient client, ManualTimeProvider clock, string command, CancellationToken cancellationToken) =>
		await ElapsedOnAsync(client, FaultHost.Target(), clock, command, cancellationToken);

	private static async Task<TimeSpan> ElapsedOnAsync(INetTillerClient client, DeviceTarget target, ManualTimeProvider clock, string command, CancellationToken cancellationToken) =>
		await client.ExecuteAsync(target, async (session, token) =>
		{
			TimeSpan before = clock.Elapsed;
			_ = await session.SendCommandAsync(command, cancellationToken: token);
			return clock.Elapsed - before;
		}, cancellationToken);

	// The transport factory of the scripted device as the session factory of a host sees it once the faults are in front of it, and the scripted device behind it.
	private (IDeviceTransportFactory Wrapped, ScriptedDeviceFactory Device) WrappedScriptedDevice()
	{
		ScriptedDeviceFactory device = new("ssh", _clock, "Acme OS 1.0");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_clock);
		INetTillerBuilder host = services.AddHost().UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), device);
		_ = services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view));
		_ = host.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));
		ServiceProvider provider = Track(Hosts.Build(services));
		_ = provider.GetRequiredService<IDeviceSessionFactory>();
		return (Assert.Single(seen!.GetServices<IDeviceTransportFactory>()), device);
	}

	/// <summary>
	/// Verifies that the decorators compose in the order of the calls, the one that was added first being the outermost layer: a recording added before the faults records what the faults left to the session (the question of the expired password), and a recording added after
	/// them records the conversation of the device as it was before the faults (its banner and prompt, and its prompt in answer to the Enter key). In both orders the session wrote the Enter key and nothing else.
	/// </summary>
	/// <param name="recordingFirst">Whether the recording decorator is added before the fault-injection decorator.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddFaultInjection_ComposesWithTheRecordingInTheOrderOfTheCalls(bool recordingFirst)
	{
		// Arrange
		FaultPlan faults = FaultPlan.Empty.ExpirePassword();
		ServiceProvider provider = Track(FaultHost.Build(_clock, decorators => _ = recordingFirst ? decorators.AddRecording().AddFaultInjection(faults) : decorators.AddFaultInjection(faults).AddRecording(), sessionLogDirectory: _directory));

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(FaultHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken));
		SessionRecording recording = await RecordingOfAsync(provider);

		// Assert
		string[] expected = recordingFirst ? [EXPIRED_QUESTION] : ["Welcome\r\nlab1.example.test>", "lab1.example.test>"];
		Assert.Equal(expected, Texts(recording, TranscriptDirection.Read));
		Assert.Equal(["\n"], Texts(recording, TranscriptDirection.Write));
	}

	/// <summary>
	/// Verifies that the verb applies the faults once whatever the number of its calls: a second call with other faults, in the same callback, changes nothing, so the first faults keep their place and the answer is delayed by the first delay only, not by the sum of two.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_Again_KeepsTheFirstFaultsAndWrapsTheTransportOnce()
	{
		// Arrange
		ServiceProvider provider = Track(FaultHost.Build(_clock, static decorators => decorators
			.AddFaultInjection(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)))
			.AddFaultInjection(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(5)))));

		// Act
		TimeSpan elapsed = await ElapsedAsync(provider.GetRequiredService<INetTillerClient>(), _clock, "show version", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(3), elapsed);
	}

	/// <summary>
	/// Verifies that a description with no fault leaves the device alone: a configuration call that commits runs to the end, the device holds the lines, and the transport factory of the protocol was reached on its nominal port.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_WithNoFault_LeavesTheSessionAsItWould()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty);
		InMemoryDevice device = FaultHost.Device(provider);

		// Act
		ConfigResult result = await LabHost.RunSessionAsync(provider.GetRequiredService<INetTillerClient>(), LabHost.SessionLines(), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(1, device.Commits);
		Assert.Equal([22], device.Ports);
		Assert.Equal(["set a", "set b"], device.Running);
	}

	/// <summary>
	/// Verifies that the wrapped factory gets the request as the call made it, including a port that the target names, and that the transport of the faulted domain is a faulted one over the protocol of the host: the key of the protocol is the one that selects it, and the
	/// nominal port is used when the call names none.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_OverTheFakeDevice_KeepsTheKeyAndThePortOfTheProtocol()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty);
		InMemoryDevice device = FaultHost.Device(provider);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.SendCommandAsync(FaultHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		_ = await client.SendCommandAsync(FaultHost.Target() with { Port = 2222 }, "show version", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([22, 2222], device.Ports);
		TransportDescriptor descriptor = Assert.Single(provider.GetServices<TransportDescriptor>());
		Assert.Equal(("fake", (int?)22), (descriptor.Key, descriptor.DefaultPort));
	}

	/// <summary>
	/// Verifies that the faults are in force on every connection of the domain and not on the first one only: two calls that open two connections to the device (the second on another port) both get their answers late by the same delay.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_FaultsEveryConnectionOfTheDomain()
	{
		// Arrange
		ServiceProvider provider = Host(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		TimeSpan first = await ElapsedOnAsync(client, FaultHost.Target(), _clock, "show version", TestContext.Current.CancellationToken);
		TimeSpan second = await ElapsedOnAsync(client, FaultHost.Target() with { Port = 2222 }, _clock, "show version", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal((TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)), (first, second));
		Assert.Equal([22, 2222], FaultHost.Device(provider).Ports);
	}

	/// <summary>
	/// Verifies that the registration that replaces the session factory keeps the lifetime of the one it replaces, whatever it was (the registrations of the hosts are singletons, but a host that registered its own session factory may have made it scoped or transient), for the
	/// default domain and for a keyed one.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	/// <param name="lifetime">The lifetime of the registration of the session factory before the verb.</param>
	[Theory]
	[InlineData(null, ServiceLifetime.Singleton)]
	[InlineData(null, ServiceLifetime.Scoped)]
	[InlineData(null, ServiceLifetime.Transient)]
	[InlineData("lab", ServiceLifetime.Singleton)]
	[InlineData("lab", ServiceLifetime.Scoped)]
	[InlineData("lab", ServiceLifetime.Transient)]
	public void AddFaultInjection_KeepsTheLifetimeOfTheSessionFactoryRegistrationItReplaces(string? domain, ServiceLifetime lifetime)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		ServiceDescriptor registered = domain is null
			? ServiceDescriptor.Describe(typeof(IDeviceSessionFactory), static _ => new RefusingSessionFactory(), lifetime)
			: ServiceDescriptor.DescribeKeyed(typeof(IDeviceSessionFactory), domain, static (_, _) => new RefusingSessionFactory(), lifetime);
		services.Add(registered);
		int index = services.IndexOf(registered);

		// Act
		_ = target.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));

		// Assert
		ServiceDescriptor replaced = services[index];
		Assert.NotSame(registered, replaced);
		Assert.Equal((typeof(IDeviceSessionFactory), domain, lifetime), (replaced.ServiceType, replaced.ServiceKey, replaced.Lifetime));
	}

	/// <summary>
	/// Verifies that the faults are in force for the credential domain of their builder only: a keyed domain with the verb gets its answers late, and the default domain beside it, which has no decorator, gets them at once.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_OnAKeyedBuilder_FaultsThatDomainOnly()
	{
		// Arrange
		(ServiceCollection services, INetTillerBuilder builder) = LabHost.Register(_clock);
		_ = builder.UseFakeDeviceProtocol();
		_ = services.AddNetTiller(configure: null, serviceKey: "lab").UseFakeDeviceProtocol().ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(3))));
		ServiceProvider provider = Track(LabHost.BuildProvider(services));

		// Act
		TimeSpan plain = await ElapsedAsync(provider.GetRequiredService<INetTillerClient>(), _clock, "show version", TestContext.Current.CancellationToken);
		TimeSpan faulted = await ElapsedAsync(provider.GetRequiredKeyedService<INetTillerClient>("lab"), _clock, "show version", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal((TimeSpan.Zero, TimeSpan.FromSeconds(3)), (plain, faulted));
	}

	/// <summary>
	/// Verifies that a host whose clock is not a manual clock is refused at the first connection with a fixed message, before anything is opened: the delays of the faults run on the manual clock, and a clock that cannot be advanced would make them real time.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task AddFaultInjection_OnAHostWithoutAManualClock_RefusesTheConnectionBeforeOpeningAnything()
	{
		// Arrange
		ServiceProvider provider = Track(FaultHost.Build(TimeProvider.System, FaultPlan.Empty));

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetTillerClient>().SendCommandAsync(FaultHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("The fault injection needs a ManualTimeProvider as the TimeProvider of the container: the delays of the faults run on the manual clock and never sleep.", failure.Message);
		Assert.Empty(FaultHost.Device(provider).Ports);
	}

	/// <summary>
	/// Verifies that a session factory that the host selected before the verb, which takes no transport factories from the container, cannot be wrapped and that the verb says so with a problem on the decorator seam of the credential domain instead of doing nothing.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddFaultInjection_AfterAnotherSessionFactoryWasSelected_ReportsAProblem(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		_ = target.UseSessionFactory<RefusingSessionFactory>().ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));

		// Act
		ServiceProvider provider = Track(Hosts.Build(services));

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "fault-injection", domain, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
		Assert.Equal("The fault injection cannot be put in front of the transport: the session factory of the credential domain is not registered by a factory delegate, which is the only registration that can be given wrapped transport factories.", finding.Text);
	}

	/// <summary>
	/// Verifies that a session factory that is registered by type after an earlier registration that is a factory is the one that the verb looks at: the later registration wins at resolution and cannot be wrapped, so the verb reports a problem and does not wrap the earlier
	/// registration, which would leave the faults out in silence.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddFaultInjection_WhenALaterTypeRegistrationWinsTheSessionFactory_ReportsAProblem(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory, RefusingSessionFactory>()
			: services.AddKeyedSingleton<IDeviceSessionFactory, RefusingSessionFactory>(domain);
		_ = target.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));

		// Act
		ServiceProvider provider = Track(Hosts.Build(services));

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "fault-injection", domain, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
	}

	/// <summary>
	/// Verifies that a session factory that the host registered as a factory but that never takes its transport factories from the container is not left unfaulted in silence: creating it fails with a fixed message that names the domain.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddFaultInjection_AroundAFactoryThatBuildsItsOwnTransports_FailsWhenItIsCreated(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(static _ => new RefusingSessionFactory())
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, static (_, _) => new RefusingSessionFactory());
		_ = target.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));
		ServiceProvider provider = Track(Hosts.Build(services));

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => domain is null ? provider.GetRequiredService<IDeviceSessionFactory>() : provider.GetRequiredKeyedService<IDeviceSessionFactory>(domain));

		// Assert
		string where = domain is null ? "the default credential domain" : "the credential domain 'lab'";
		Assert.Equal("The fault injection cannot be applied to " + where + ": its session factory did not take its transport factories from the container.", failure.Message);
	}

	/// <summary>
	/// Verifies what the registration that replaces the session factory hands to the factory it runs: a container whose transport factories of the credential domain come back wrapped, whichever way they are asked for, and still named by their protocol's key, while the
	/// transport factories of any other domain, a keyed service that is not the list of factories, and every other service are the container's own.
	/// </summary>
	/// <param name="domain">The service key of the builder that adds the faults, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddFaultInjection_AroundAFactoryRegistration_WrapsTheTransportFactoriesOfItsDomainOnly(string? domain)
	{
		// Arrange
		StubTransportFactory plain = new("ssh");
		StubTransportFactory lab = new("ssh");
		StubTransportFactory third = new("ssh");
		StubTransportFactory upper = new("ssh");
		IServiceProvider? seen = null;
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("lab2", third);
		_ = services.AddKeyedSingleton<IDeviceTransportFactory>("LAB", upper);
		INetTillerBuilder host = services.AddHost().UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), plain);
		INetTillerBuilder labHost = services.AddNetTiller(configure: null, serviceKey: "lab").UseCustomProtocol(Hosts.TEST_OWNER, TransportDescriptor.ForSshLike(), lab);
		_ = domain is null
			? services.AddSingleton<IDeviceSessionFactory>(provider => CaptureOnCreation(provider, null, view => seen = view))
			: services.AddKeyedSingleton<IDeviceSessionFactory>(domain, (provider, _) => CaptureOnCreation(provider, domain, view => seen = view));
		_ = (domain is null ? host : labHost).ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));
		ServiceProvider provider = Track(Hosts.Build(services));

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
		Assert.Same(_clock, view.GetService(typeof(TimeProvider)));
	}

	/// <summary>
	/// Verifies that the transport factory that is wrapped gets the request and the token of the call as they were given, and that what it returns is wrapped in a fault-injecting transport.
	/// </summary>
	[Fact]
	public async Task AddFaultInjection_WrappedFactory_PassesTheRequestAndTheTokenToTheWrappedFactory()
	{
		// Arrange
		(IDeviceTransportFactory wrapped, ScriptedDeviceFactory device) = WrappedScriptedDevice();
		using CancellationTokenSource source = new();
		DeviceTransportRequest request = new() { Host = Hosts.DEVICE_HOST, Port = 22, DeviceType = Hosts.TRANSPORT_ONLY, TimeProvider = _clock };

		// Act
		IDeviceTransport transport = await wrapped.CreateAsync(request, source.Token);
		await transport.DisposeAsync();

		// Assert
		Assert.IsType<FaultInjectingTransport>(transport);
		Assert.Same(request, Assert.Single(device.Requests));
		Assert.Equal(source.Token, Assert.Single(device.Tokens));
	}

	/// <summary>
	/// Verifies that the transport factory that is wrapped refuses a request that is missing, and names the parameter, before it looks at the request or asks the wrapped factory for a transport.
	/// </summary>
	[Fact]
	public async Task AddFaultInjection_WrappedFactory_RefusesAMissingRequest()
	{
		// Arrange
		(IDeviceTransportFactory wrapped, ScriptedDeviceFactory device) = WrappedScriptedDevice();

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(async () => await wrapped.CreateAsync(null!, Ct));

		// Assert
		Assert.Equal("request", failure.ParamName);
		Assert.Empty(device.Requests);
	}

	private static RefusingSessionFactory CaptureOnCreation(IServiceProvider provider, string? domain, Action<IServiceProvider> capture)
	{
		// Takes the transport factories of its domain from the container, as the built-in session factory does, and keeps the container it was given.
		_ = domain is null ? provider.GetServices<IDeviceTransportFactory>() : provider.GetKeyedServices<IDeviceTransportFactory>(domain);
		capture(provider);
		return new RefusingSessionFactory();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class RefusingSessionFactory : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
