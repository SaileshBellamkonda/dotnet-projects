// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.TestKit.Fixtures.ProtocolRegistrations;

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Tests of the verbs that select and update the session protocol of a credential domain: <c>UseCustomProtocol</c> registers the transport factory, takes the place of the previous protocol of the domain and records
/// itself in the feature log, and <c>UpdateCustomProtocol</c> changes the selected protocol in place or reports that there is nothing to change.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UseCustomProtocolTests
{
	private const string OWNER = "Acme.Links";

	private const string OTHER_OWNER = "Acme.Other";

	private const string CLAIM_OWNER = "Acme.Claim";

	private const string LINK = "acme-link";

	private const string OTHER_LINK = "acme-other";

	private const string LAB = "lab";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(ServiceProvider provider) => provider.GetRequiredService<FeatureCatalog>();

	private static FeatureRecord Record(string key, FeatureAction action, string owner, string? domain = null) =>
		new(FeatureSeams.SESSION_PROTOCOL, key, action, FeatureScope.Domain, domain, owner);

	#region Registering and recording

	/// <summary>
	/// Verifies that a first selection registers the factory for the default domain, is recorded as selected for that domain under the owner that was passed, and leaves no finding.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_OnAFreshBuilder_RegistersTheFactory_AndRecordsSelectedWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		StubFactory factory = new(LINK);

		// Act
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder returned = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), factory);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Same(factory, Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).History);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that a selection from the builder of a credential domain registers a keyed factory, none for the default domain, and carries the service key of the builder in its record.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InAKeyedDomain_RegistersAKeyedFactory_AndRecordsTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		StubFactory factory = new(LINK);

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), factory);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(factory, provider.GetRequiredKeyedService<IDeviceTransportFactory>(LAB));
		Assert.Empty(provider.GetServices<IDeviceTransportFactory>());
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER, LAB)], CatalogOf(provider).Effective);
	}

	/// <summary>
	/// Verifies that a factory whose own name differs from the protocol name is registered under the protocol name, and that a factory of the same name is registered as it is.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WhenTheFactoryNameDiffers_RegistersTheFactoryUnderTheProtocolName()
	{
		// Arrange
		ServiceCollection services = new();
		StubFactory same = new(LINK);
		StubFactory other = new("something-else");
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), same);
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), other);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(same, Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		IDeviceTransportFactory renamed = provider.GetRequiredKeyedService<IDeviceTransportFactory>(LAB);
		Assert.Equal(LINK, renamed.Name);
		Assert.NotSame(other, renamed);
	}

	/// <summary>
	/// Verifies that the overload with a factory delegate does not call it while the services are registered, calls it once the container resolves the factory, and registers the result under the protocol name.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithAFactoryDelegate_CreatesTheFactoryWhenTheContainerResolvesIt()
	{
		// Arrange
		ServiceCollection services = new();
		int created = 0;
		StubFactory factory = new("something-else");

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), provider =>
		{
			Assert.NotNull(provider);
			created++;
			return factory;
		});
		int createdAtRegistration = created;
		using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceTransportFactory resolved = Assert.Single(provider.GetServices<IDeviceTransportFactory>());

		// Assert
		Assert.Equal(0, createdAtRegistration);
		Assert.Equal(1, created);
		Assert.Equal(LINK, resolved.Name);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
	}

	/// <summary>
	/// Verifies that a selection from a keyed builder with a factory delegate registers a keyed factory that the container creates.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithAFactoryDelegate_InAKeyedDomain_RegistersAKeyedFactory()
	{
		// Arrange
		ServiceCollection services = new();
		StubFactory factory = new(LINK);

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), _ => factory);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(factory, provider.GetRequiredKeyedService<IDeviceTransportFactory>(LAB));
		Assert.Empty(provider.GetServices<IDeviceTransportFactory>());
	}

	/// <summary>
	/// Verifies that the container does not dispose a factory instance the caller passed, which stays owned by the caller.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithAnInstance_DoesNotDisposeIt()
	{
		// Arrange
		ServiceCollection services = new();
		using DisposableFactory factory = new(LINK);
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), factory);
		ServiceProvider provider = services.BuildServiceProvider();
		_ = provider.GetServices<IDeviceTransportFactory>().ToArray();

		// Act
		provider.Dispose();

		// Assert
		Assert.False(factory.Disposed);
	}

	#endregion

	#region A custom protocol needs no option

	/// <summary>
	/// Verifies that a protocol under a name other than ssh and telnet is used with no option set, whichever way it was registered: the selection is the consent.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	/// <param name="viaDelegate">Whether the factory is registered with the overload that takes a delegate.</param>
	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task UseCustomProtocol_OfACustomProtocol_IsUsedWithNoOptionSet(bool keyed, bool viaDelegate)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		StubFactory factory = new(LINK);
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain);
		_ = viaDelegate ? builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), _ => factory) : builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), factory);
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceSessionFactory sessions = Assert.IsType<DeviceSessionFactory>(keyed ? provider.GetRequiredKeyedService<IDeviceSessionFactory>(LAB) : provider.GetRequiredService<IDeviceSessionFactory>());
		TerminalSpec terminal = AllDrivers.Registry.Resolve("linux").Platform.Terminal;
		DeviceConnectionOptions connection = new()
		{
			Host = "device.example.com",
			Port = 4000,
			DeviceType = "linux",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = "pw",
			ConnectionTimeout = TimeSpan.FromSeconds(5),
			SessionCloseTimeout = TimeSpan.FromSeconds(6),
			MaxBufferedOutputLength = 4321,
			TimeProvider = TimeProvider.System,
		};

		// Act
		Func<Task> open = async () => await sessions.OpenTransportAsync(LINK, terminal, connection, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<NotSupportedException>(open);
		Assert.Equal(1, factory.Opened);
	}

	#endregion

	#region A name that another owner added

	/// <summary>
	/// Verifies that a selection of the name that another owner added takes the claim over: the factory of the claim goes, the selection is in force, and nothing is reported, as the host replaced the transport of the package.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_AfterAnotherOwnerAddedTheName_TakesTheClaimOver_WithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = AddClaim(services.AddNetTillerWithoutDefaultRecords(), LINK);
		StubFactory host = new(LINK);

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), host);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(host, Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Added, CLAIM_OWNER), Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).History);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that a selection of another name than the one another owner added replaces the protocol of the claim, as information.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithAnotherNameThanTheClaim_ReplacesTheClaimedProtocol_AsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = AddClaim(services.AddNetTillerWithoutDefaultRecords(), LINK);

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([OTHER_LINK], FactoryNames(provider, null));
		Assert.Equal([Record(OTHER_LINK, FeatureAction.Replaced, OWNER)], CatalogOf(provider).Effective);
		Assert.Equal(FeatureSeverity.Information, Assert.Single(ProtocolFindings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that another owner that adds a name after the host selected it is a problem, because two sources supply one protocol; the first selection stays in force.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_BeforeAnotherOwnerAddsTheName_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));

		// Act
		_ = AddClaim(builder, LINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(FeatureOperations.ADDED_BY_ANOTHER_OWNER, problem.Text);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that the verbs refuse a missing builder, descriptor, factory or callback, and an owner or update name outside the grammar of the feature log, with text that does not repeat the value.
	/// </summary>
	[Fact]
	public void TheProtocolVerbs_RefuseBadArguments()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		StubFactory factory = new(LINK);
		TransportDescriptor descriptor = TransportDescriptor.ForCustom(LINK);

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseCustomProtocol(null!, OWNER, descriptor, factory));
		_ = Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseCustomProtocol(null!, OWNER, descriptor, _ => factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, descriptor, (IDeviceTransportFactory)null!));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, descriptor, (Func<IServiceProvider, IDeviceTransportFactory>)null!));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(null!, descriptor, factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, null!, factory));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseCustomProtocol(OWNER, null!, _ => factory));
		_ = Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UpdateCustomProtocol(null!, OWNER, LINK, static () => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateCustomProtocol(OWNER, LINK, null!));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateCustomProtocol(null!, LINK, static () => { }));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UpdateCustomProtocol(OWNER, null!, static () => { }));

		foreach (string invalid in (string[])[string.Empty, " ", "has space", "secret value!", new string('a', 65)])
		{
			_ = Assert.ThrowsAny<ArgumentException>(() => builder.UseCustomProtocol(invalid, descriptor, factory));
			_ = Assert.ThrowsAny<ArgumentException>(() => builder.UseCustomProtocol(invalid, descriptor, _ => factory));
			_ = Assert.ThrowsAny<ArgumentException>(() => builder.UpdateCustomProtocol(invalid, LINK, static () => { }));
			_ = Assert.ThrowsAny<ArgumentException>(() => builder.UpdateCustomProtocol(OWNER, invalid, static () => { }));
		}

		foreach (string echoed in (string[])["has space", "secret value!", new string('a', 65)])
		{
			ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => builder.UseCustomProtocol(echoed, descriptor, factory));
			Assert.DoesNotContain(echoed, failure.Message, StringComparison.Ordinal);
		}

		Assert.DoesNotContain(services, static item => item.ServiceType == typeof(IDeviceTransportFactory) || item.ServiceType == typeof(TransportDescriptor));
	}

	/// <summary>
	/// Verifies that a name inside the grammar of protocol names is registered and recorded under that name.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("ssh")]
	[InlineData("acme-link")]
	[InlineData("a1-b2")]
	[InlineData("x")]
	public void UseCustomProtocol_WithAValidName_RegistersAndRecordsItUnderThatName(string name)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(name), new StubFactory(name));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([name], FactoryNames(provider, null));
		Assert.Equal([Record(name, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
	}

	/// <summary>
	/// Verifies that the longest valid protocol name is recorded and that one character more cannot be turned into a descriptor.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_WithTheLongestValidName_RecordsIt_AndOneCharacterMoreIsRefused()
	{
		// Arrange
		string longest = new('a', 32);
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(longest), new StubFactory(longest));
		_ = Assert.Throws<ArgumentException>(() => TransportDescriptor.ForCustom(longest + "a"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([Record(longest, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
		Assert.Equal([longest], FactoryNames(provider, null));
	}

	#endregion

	/// <summary>A verb of another package: it registers its factory for the credential domain of the builder and adds the name to the feature log under its own owner.</summary>
	private static INetTillerBuilder AddClaim(INetTillerBuilder builder, string transport)
	{
		StubFactory factory = new(transport);
		if (builder.Name is null)
		{
			builder.Services.AddSingleton<IDeviceTransportFactory>(factory);
		}
		else
		{
			builder.Services.AddKeyedSingleton<IDeviceTransportFactory>(builder.Name, factory);
		}

		_ = FeatureOperations.Add(builder, CLAIM_OWNER, FeatureSeams.SESSION_PROTOCOL, transport, FeatureScope.Domain);
		return builder;
	}

	private class StubFactory(string name) : IDeviceTransportFactory
	{
		public string Name { get; } = name;

		public int Opened { get; private set; }

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			Opened++;
			throw new NotSupportedException();
		}
	}

	private sealed class DisposableFactory(string name) : StubFactory(name), IDisposable
	{
		public bool Disposed { get; private set; }

		public void Dispose() => Disposed = true;
	}
}
