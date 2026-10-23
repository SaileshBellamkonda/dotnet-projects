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
public sealed class UseCustomProtocolTests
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

	#region Exclusive per credential domain

	/// <summary>
	/// Verifies that repeating the same selection leaves one factory registration and the protocol in force once, and records the repeat as a replacement that is information.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_Twice_LeavesOneFactoryRegistration_AndRecordsReplacedAsInformation(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain);
		StubFactory second = new(LINK);

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK)).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), second);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, domain));
		Assert.Same(second, keyed ? provider.GetRequiredKeyedService<IDeviceTransportFactory>(LAB) : Assert.Single(provider.GetServices<IDeviceTransportFactory>()));
		Assert.Equal([Record(LINK, FeatureAction.Replaced, OWNER, domain)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER, domain), Record(LINK, FeatureAction.Replaced, OWNER, domain)], CatalogOf(provider).History);
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, domain, FeatureSeverity.Information, FeatureOperations.SELECTION_REPLACED, OWNER), finding);
	}

	/// <summary>
	/// Verifies that selecting another protocol replaces the first one: only the second factory is registered and in force, the history keeps both selections, and the replacement is information, with the wording that
	/// names another package when another package made the first selection.
	/// </summary>
	/// <param name="sameOwner">Whether both selections come from one owner.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseCustomProtocol_WithAnotherName_ReplacesTheFirstProtocol_AsInformation(bool sameOwner)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		string secondOwner = sameOwner ? OWNER : OTHER_OWNER;

		// Act
		_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK)).UseCustomProtocol(secondOwner, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([OTHER_LINK], FactoryNames(provider, null));
		Assert.Equal([Record(OTHER_LINK, FeatureAction.Replaced, secondOwner)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(OTHER_LINK, FeatureAction.Replaced, secondOwner)], CatalogOf(provider).History);
		FeatureFinding finding = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(sameOwner ? FeatureOperations.SELECTION_REPLACED : FeatureOperations.SELECTION_REPLACED_OF_ANOTHER_OWNER, finding.Text);
		Assert.Equal(secondOwner, finding.Owner);
	}

	/// <summary>
	/// Verifies that a selection removes a factory the host registered in the service collection for the domain, because the domain has one session protocol.
	/// </summary>
	/// <param name="keyed">Whether the builder has a service key.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UseCustomProtocol_RemovesAFactoryThatWasRegisteredDirectlyForTheDomain(bool keyed)
	{
		// Arrange
		string? domain = keyed ? LAB : null;
		ServiceCollection services = new();
		if (keyed)
		{
			_ = services.AddKeyedSingleton<IDeviceTransportFactory>(LAB, new StubFactory("direct"));
		}
		else
		{
			_ = services.AddSingleton<IDeviceTransportFactory>(new StubFactory("direct"));
		}

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: domain).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, domain));
	}

	/// <summary>
	/// Verifies that the credential domains select independently: a selection in one domain neither removes the factory nor changes the protocol in force of another, and each domain keeps its own history.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_InTwoDomains_LeavesTheSelectionOfEachDomainAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: LAB).UseCustomProtocol(OTHER_OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([LINK], FactoryNames(provider, null));
		Assert.Equal([LINK], FactoryNames(provider, LAB));
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Replaced, OTHER_OWNER, LAB)], CatalogOf(provider).Effective);
		Assert.Equal(FeatureSeverity.Information, Assert.Single(ProtocolFindings(provider)).Severity);
	}

	/// <summary>
	/// Verifies that a selection reports no problem however it is repeated or replaced inside one builder, so the host starts.
	/// </summary>
	[Fact]
	public void UseCustomProtocol_RepeatedAndReplacedInOneBuilder_NeverMakesTheOptionsFail()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = builder
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK))
			.UseCustomProtocol(OTHER_OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		Assert.NotNull(options);
		Assert.DoesNotContain(ProtocolFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Equal([LINK], FactoryNames(provider, null));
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

	#region Updating the selected protocol

	/// <summary>
	/// Verifies that an update of the protocol in force runs the change once, is recorded as updated, keeps the record that put the protocol in force, and reports nothing.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_WhenTheProtocolIsSelected_RunsTheChange_AndRecordsUpdated()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		INetTillerBuilder returned = builder.UpdateCustomProtocol(OTHER_OWNER, LINK, () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(1, changes);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).Effective);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Updated, OTHER_OWNER)], CatalogOf(provider).History);
		Assert.Empty(ProtocolFindings(provider));
	}

	/// <summary>
	/// Verifies that an update of a protocol that is not in force is a problem with fixed text, records no update, and does not run the change, whether nothing was selected or another protocol was.
	/// </summary>
	/// <param name="anotherSelected">Whether another protocol is selected in the domain.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void UpdateCustomProtocol_WhenTheProtocolIsAbsent_RecordsAProblem_AndDoesNotRunTheChange(bool anotherSelected)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		if (anotherSelected)
		{
			_ = builder.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));
		}

		int changes = 0;

		// Act
		_ = builder.UpdateCustomProtocol(OWNER, LINK, () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, changes);
		FeatureFinding problem = Assert.Single(ProtocolFindings(provider));
		Assert.Equal(new FeatureFinding(FeatureSeams.SESSION_PROTOCOL, LINK, null, FeatureSeverity.Problem, FeatureOperations.NOTHING_TO_UPDATE, OWNER), problem);
		Assert.DoesNotContain(CatalogOf(provider).History, static record => record.Action == FeatureAction.Updated);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Single(failure.Failures);
	}

	/// <summary>
	/// Verifies that an update after the protocol was replaced by another one is a problem as well, because the update would change what is no longer in force.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_AfterTheProtocolWasReplaced_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords()
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK))
			.UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(OTHER_LINK), new StubFactory(OTHER_LINK));

		// Act
		_ = builder.UpdateCustomProtocol(OWNER, LINK, static () => throw new InvalidOperationException("must not run"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Contains(ProtocolFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem && finding.Text == FeatureOperations.NOTHING_TO_UPDATE);
	}

	/// <summary>
	/// Verifies that the name of an update is judged with the grammar of the name of a protocol, not the wider one of the feature log: a name that no protocol can have is refused with text that does not repeat it, and nothing is recorded.
	/// </summary>
	/// <param name="name">A name that is valid for the feature log and cannot be the name of a protocol.</param>
	[Theory]
	[InlineData("Acme.Link")]
	[InlineData("acme_link")]
	[InlineData("1acme")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void UpdateCustomProtocol_WithANameNoProtocolCanHave_Throws_AndRecordsNothing(string name)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => builder.UpdateCustomProtocol(OWNER, name, () => changes++));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, changes);
		Assert.DoesNotContain(name, failure.Message, StringComparison.Ordinal);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER)], CatalogOf(provider).History);
	}

	/// <summary>
	/// Verifies that the name of an update is compared with the name of the protocol in force without regard to case, as the documentation says.
	/// </summary>
	[Fact]
	public void UpdateCustomProtocol_WithTheNameInAnotherCase_UpdatesTheProtocolInForce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseCustomProtocol(OWNER, TransportDescriptor.ForCustom(LINK), new StubFactory(LINK));
		int changes = 0;

		// Act
		_ = builder.UpdateCustomProtocol(OTHER_OWNER, LINK.ToUpperInvariant(), () => changes++);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, changes);
		Assert.Equal([Record(LINK, FeatureAction.Selected, OWNER), Record(LINK, FeatureAction.Updated, OTHER_OWNER)], CatalogOf(provider).History);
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
