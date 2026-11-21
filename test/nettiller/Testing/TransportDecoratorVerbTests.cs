// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the verbs that add the recording and the fault-injection decorators to the credential domain: that they are recorded in order and once, that they belong to the domain of their builder, and that they declare no protocol of their own, so the
/// domain reports the descriptor of the protocol they wrap unchanged whatever the order of the calls.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportDecoratorVerbTests : IDisposable
{
	private const string PACKAGE = "GoldBull.NetTiller.Testing";

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static FeatureRecord Decorator(string key, string? domain = null) =>
		new(FeatureSeams.TRANSPORT_DECORATOR, key, FeatureAction.Added, FeatureScope.Domain, domain, PACKAGE);

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = Hosts.Build(services);
		_providers.Add(provider);
		return provider;
	}

	/// <summary>
	/// Verifies that the two verbs record their decorator on the transport-decorator seam, for the default domain, under the owner of the package, in the order the verbs were called.
	/// </summary>
	/// <param name="recordingFirst">Whether the recording decorator is added before the fault-injection decorator.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Add_OfBothDecorators_RecordsThemInTheOrderOfTheCalls(bool recordingFirst)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost().ConfigureDecorators(decorators => _ = recordingFirst ? decorators.AddRecording().AddFaultInjection(FaultPlan.Empty) : decorators.AddFaultInjection(FaultPlan.Empty).AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureRecord[] expected = recordingFirst ? [Decorator("recording"), Decorator("fault-injection")] : [Decorator("fault-injection"), Decorator("recording")];
		Assert.Equal(expected, Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
	}

	/// <summary>
	/// Verifies that adding a decorator again, in the same callback or in a later one of the same builder, writes no record and no finding and keeps the position of the first addition: the history of the seam holds exactly the two first additions.
	/// </summary>
	[Fact]
	public void Add_OfADecoratorAgain_RecordsItOnceAndKeepsItsPosition()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost()
			.ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty).AddRecording())
			.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty).AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal([Decorator("recording"), Decorator("fault-injection")], Hosts.History(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that a decorator added through a builder with a service key belongs to that domain only: it is recorded with the key, and the default domain has none.
	/// </summary>
	[Fact]
	public void Add_ThroughAKeyedBuilder_RecordsTheDecoratorForItsDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddHost();
		_ = services.AddNetTiller(configure: null, serviceKey: "lab").ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty));

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal([Decorator("recording", "lab"), Decorator("fault-injection", "lab")], Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
	}

	/// <summary>
	/// Verifies that a decorator that another package added under the same key is not added a second time: the first owner keeps it and the call is reported as a problem.
	/// </summary>
	[Fact]
	public void Add_OfAKeyThatAnotherPackageAdded_ChangesNothingAndReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		_ = host.ConfigureDecorators(decorators => _ = FeatureOperations.Add(decorators, Hosts.TEST_OWNER, FeatureSeams.TRANSPORT_DECORATOR, "recording", FeatureScope.Domain));
		_ = host.ConfigureDecorators(static decorators => decorators.AddRecording());

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		FeatureRecord record = Assert.Single(Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.Equal(new FeatureRecord(FeatureSeams.TRANSPORT_DECORATOR, "recording", FeatureAction.Added, FeatureScope.Domain, null, Hosts.TEST_OWNER), record);
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal((FeatureSeams.TRANSPORT_DECORATOR, "recording", (string?)null, FeatureSeverity.Problem, PACKAGE), (finding.Seam, finding.Key, finding.Domain, finding.Severity, finding.Owner));
	}

	/// <summary>
	/// Verifies that the fault-injection decorator adds no registration and replaces exactly one: the registration of the session factory of its credential domain, in place, as a factory registration with the lifetime the original had, while the factory, the
	/// descriptor and every other registration are the very same instances.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddFaultInjection_ReplacesTheSessionFactoryRegistrationOfItsDomainOnly(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		_ = services.AddNetTiller(configure: null, serviceKey: "other");
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		_ = target.UseReplayProtocol();
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = target.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty));

		// Assert
		ServiceDescriptor[] after = [.. services];
		Assert.Equal(before.Length, after.Length);
		int[] changed = [.. Enumerable.Range(0, after.Length).Where(index => !ReferenceEquals(before[index], after[index]))];
		int replaced = Assert.Single(changed);
		Assert.Equal((typeof(IDeviceSessionFactory), domain, ServiceLifetime.Singleton), (after[replaced].ServiceType, after[replaced].ServiceKey, after[replaced].Lifetime));
		Assert.Equal((typeof(IDeviceSessionFactory), domain), (before[replaced].ServiceType, before[replaced].ServiceKey));
		Assert.True(domain is null ? after[replaced].ImplementationFactory is not null : after[replaced].KeyedImplementationFactory is not null);
	}

	/// <summary>
	/// Verifies that a second call of the fault-injection verb for the same domain, in the same callback or a later one, with other faults, changes nothing in the collection: not one registration is replaced again, so the transports are wrapped once.
	/// </summary>
	[Fact]
	public void AddFaultInjection_Again_ReplacesNoRegistrationAFurtherTime()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost().UseReplayProtocol().ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty.DropAfter("commit")));
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = host.ConfigureDecorators(static decorators => decorators.AddFaultInjection(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(1))).AddFaultInjection(FaultPlan.Empty));

		// Assert
		Assert.Equal(before, [.. services]);
	}

	/// <summary>
	/// Verifies that the recording decorator adds no registration and replaces exactly one: the registration of the session factory of its credential domain, in place, as a factory registration with the lifetime the original had, while the
	/// factory, the descriptor and every other registration are the very same instances.
	/// </summary>
	/// <param name="domain">The service key of the builder, or <see langword="null"/> for the default builder.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void AddRecording_ReplacesTheSessionFactoryRegistrationOfItsDomainOnly(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();
		_ = services.AddNetTiller(configure: null, serviceKey: "other");
		INetTillerBuilder target = domain is null ? host : services.AddNetTiller(configure: null, serviceKey: domain);
		_ = target.UseReplayProtocol();
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = target.ConfigureDecorators(static decorators => decorators.AddRecording());

		// Assert
		ServiceDescriptor[] after = [.. services];
		Assert.Equal(before.Length, after.Length);
		int[] changed = [.. Enumerable.Range(0, after.Length).Where(index => !ReferenceEquals(before[index], after[index]))];
		int replaced = Assert.Single(changed);
		Assert.Equal((typeof(IDeviceSessionFactory), domain, ServiceLifetime.Singleton), (after[replaced].ServiceType, after[replaced].ServiceKey, after[replaced].Lifetime));
		Assert.Equal((typeof(IDeviceSessionFactory), domain), (before[replaced].ServiceType, before[replaced].ServiceKey));
		Assert.True(domain is null ? after[replaced].ImplementationFactory is not null : after[replaced].KeyedImplementationFactory is not null);
	}

	/// <summary>
	/// Verifies that the domain reports the descriptor of the wrapped protocol unchanged with the decorators in place: the same descriptor value, the only descriptor of the domain, and the endpoint of a call on its nominal port.
	/// </summary>
	/// <param name="key">The key of the protocol the decorators wrap.</param>
	[Theory]
	[InlineData("replay")]
	[InlineData("fake")]
	public void Decorators_AfterTheProtocol_ReportItsDescriptorUnchanged(string key)
	{
		// Arrange
		ServiceCollection bare = new();
		ServiceCollection decorated = new();
		_ = Select(bare.AddHost(), key);
		_ = Select(decorated.AddHost(), key).ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty));

		// Act
		ServiceProvider bareProvider = Build(bare);
		ServiceProvider decoratedProvider = Build(decorated);
		TransportDescriptor wrapped = Assert.Single(decoratedProvider.GetServices<TransportDescriptor>());
		bool resolved = decoratedProvider.GetRequiredService<IDeviceEndpointResolver>().TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? endpoint);

		// Assert
		Assert.Equal(Assert.Single(bareProvider.GetServices<TransportDescriptor>()), wrapped);
		Assert.Equal((key, (int?)22), (wrapped.Key, wrapped.DefaultPort));
		Assert.True(resolved);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 22), endpoint);
	}

	/// <summary>
	/// Verifies that the domain reports the descriptor of a protocol that another package supplied unchanged, with members that are not the defaults of a descriptor and not those of the protocols of this package (no default port, both capabilities off, a user name
	/// and a password required, a dialog login, a configuration read that skips its checks), and that the decorators declare no protocol of their own: the domain still holds that one descriptor and that one factory.
	/// </summary>
	[Fact]
	public void Decorators_OverAProtocolOfAnotherPackage_ReportItsDescriptorUnchangedAndDeclareNone()
	{
		// Arrange
		TransportDescriptor expected = new()
		{
			Key = "acme-link",
			DefaultPort = null,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = TransportLoginStyle.InBandDialog,
			SupportsFileChannel = false,
			SupportsShelllessConnection = false,
			TelemetryName = "acme-link",
			SkipsConfigPreflight = true,
		};
		TransportDescriptor supplied = new()
		{
			Key = "acme-link",
			DefaultPort = null,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Password,
			Login = TransportLoginStyle.InBandDialog,
			SupportsFileChannel = false,
			SupportsShelllessConnection = false,
			TelemetryName = "acme-link",
			SkipsConfigPreflight = true,
		};
		ServiceCollection services = new();
		_ = services.AddHost().UseCustomProtocol(Hosts.TEST_OWNER, supplied, new StubTransportFactory("acme-link")).ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty));

		// Act
		ServiceProvider provider = Build(services);
		TransportDescriptor wrapped = Assert.Single(provider.GetServices<TransportDescriptor>());
		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());
		IDeviceEndpointResolver resolver = provider.GetRequiredService<IDeviceEndpointResolver>();
		bool unresolved = resolver.TryResolve(new DeviceTarget(Hosts.DEVICE_HOST), out DeviceEndpoint? none);
		bool named = resolver.TryResolve(new DeviceTarget(Hosts.DEVICE_HOST, Port: 2222), out DeviceEndpoint? endpoint);

		// Assert
		Assert.Equal(expected, wrapped);
		Assert.Equal("acme-link", factory.Name);
		Assert.False(unresolved);
		Assert.Null(none);
		Assert.True(named);
		Assert.Equal(new DeviceEndpoint(Hosts.DEVICE_HOST, 2222), endpoint);
	}

	/// <summary>
	/// Verifies that decorators added before the protocol is selected stay in force when it is, and that a protocol selected after them is the one the domain reports.
	/// </summary>
	[Fact]
	public void Decorators_BeforeTheProtocol_StayInForceWhenTheProtocolIsSelected()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost().ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty));
		_ = host.UseReplayProtocol();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal([Decorator("recording"), Decorator("fault-injection")], Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
		Assert.Equal("replay", Assert.Single(provider.GetServices<TransportDescriptor>()).Key);
	}

	/// <summary>
	/// Verifies that decorators stay in force when another protocol replaces the one they were added over, and that the domain then reports the descriptor of the new protocol.
	/// </summary>
	[Fact]
	public void Decorators_WhenAnotherProtocolReplacesTheWrappedOne_StayInForce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost().UseReplayProtocol().ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty));
		_ = host.UseFakeDeviceProtocol();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal([Decorator("recording"), Decorator("fault-injection")], Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
		TransportDescriptor descriptor = Assert.Single(provider.GetServices<TransportDescriptor>());
		Assert.Equal(("fake", (int?)22), (descriptor.Key, descriptor.DefaultPort));
	}

	/// <summary>
	/// Verifies that the fault-injection verb refuses <see langword="null"/> faults with an argument exception that names the parameter, and that it refuses them before it records anything: the host has no record of the decorator.
	/// </summary>
	[Fact]
	public void AddFaultInjection_WithNullFaults_ThrowsBeforeRecordingTheDecorator()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder host = services.AddHost();

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => host.ConfigureDecorators(static decorators => decorators.AddFaultInjection(null!)));
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Equal("faults", failure.ParamName);
		Assert.Empty(Hosts.Records(provider, FeatureSeams.TRANSPORT_DECORATOR));
	}

	/// <summary>
	/// Verifies that both verbs refuse a <see langword="null"/> builder with an argument exception that names the parameter.
	/// </summary>
	/// <param name="recording">Whether the recording verb is called; otherwise the fault-injection verb is.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Add_WithANullBuilder_Throws(bool recording)
	{
		// Arrange
		IDecoratorsBuilder builder = null!;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => recording ? builder.AddRecording() : builder.AddFaultInjection(FaultPlan.Empty));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	private static INetTillerBuilder Select(INetTillerBuilder builder, string key) => key switch
	{
		"replay" => builder.UseReplayProtocol(),
		"fake" => builder.UseFakeDeviceProtocol(),
		_ => throw new ArgumentOutOfRangeException(nameof(key), "The test names a verb that the package does not have."),
	};
}
