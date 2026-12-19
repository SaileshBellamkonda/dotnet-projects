// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint model

using System.Reflection;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>Tests of the verbs that register, change and remove an endpoint protocol of a credential domain: what they record, what the registry of the domain lists and what fails the start of the host.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointRegistrationTests
{
	private const string OWNER = "Contoso.Endpoints.Echo";

	private const string OTHER_OWNER = "Contoso.Endpoints.Loopback";

	private const string LAB = "lab";

	private static DeviceEndpointDescriptor Echo(string key = "echo") => new() { Key = key, DefaultPort = 7 };

	private static IDeviceEndpointRegistry Registry(ServiceProvider provider, string? domain = null) =>
		domain is null ? provider.GetRequiredService<IDeviceEndpointRegistry>() : provider.GetRequiredKeyedService<IDeviceEndpointRegistry>(domain);

	private static FeatureRecord[] Records(IReadOnlyList<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.MANAGEMENT_CAPABILITY)];

	private static string[] Problems(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().OpenProblems.Select(static finding => finding.Text)];

	private static string StartFailure(ServiceProvider provider) =>
		string.Join('\n', Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value).Failures);

	/// <summary>Verifies that adding records the protocol for the credential domain, lists it in the registry of the domain, and leaves the session protocol of the domain alone.</summary>
	[Fact]
	public void Add_RecordsTheProtocol_AndListsItInTheRegistry_WithoutSelectingASessionProtocol()
	{
		ServiceCollection services = new();
		DeviceEndpointDescriptor descriptor = Echo();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, descriptor);
		using ServiceProvider provider = services.BuildServiceProvider();

		FeatureRecord record = Assert.Single(Records(provider.GetRequiredService<FeatureCatalog>().Effective));
		Assert.Equal(new FeatureRecord(FeatureSeams.MANAGEMENT_CAPABILITY, "echo", FeatureAction.Added, FeatureScope.Domain, null, OWNER), record);
		Assert.Same(descriptor, Assert.Single(Registry(provider).Descriptors));
		Assert.True(Registry(provider).TryGet("echo", out DeviceEndpointDescriptor? found));
		Assert.Same(descriptor, found);
		Assert.Empty(provider.GetServices<IDeviceTransportFactory>());
		Assert.Empty(provider.GetServices<TransportDescriptor>());
		Assert.Empty(Problems(provider));
	}

	/// <summary>Verifies that the registry lists the protocols in the order they were added, and that adding one again changes nothing.</summary>
	[Fact]
	public void Add_Twice_ChangesNothing_AndTheRegistryKeepsTheOrder()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller().AddEndpointProtocol(OWNER, Echo()).AddEndpointProtocol(OWNER, Echo("loopback"));
		int registrations = services.Count;

		_ = builder.AddEndpointProtocol(OWNER, Echo());
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(registrations, services.Count);
		Assert.Equal(["echo", "loopback"], Registry(provider).Descriptors.Select(static item => item.Key));
		Assert.Equal(2, Records(provider.GetRequiredService<FeatureCatalog>().History).Length);
	}

	/// <summary>Verifies that a key that another package added fails the start of the host with the fixed text, and that the first descriptor stays.</summary>
	[Fact]
	public void Add_TheKeyOfAnotherOwner_FailsTheStart_AndKeepsTheFirst()
	{
		ServiceCollection services = new();
		DeviceEndpointDescriptor first = Echo();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, first).AddEndpointProtocol(OTHER_OWNER, Echo());
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Contains("NetTiller feature problem on the seam 'management-capability' (key 'echo'): The item was added before by another package", StartFailure(provider), StringComparison.Ordinal);
		Assert.Same(first, Assert.Single(Registry(provider).Descriptors));
	}

	/// <summary>Verifies that every problem of a descriptor fails the start of the host, and that nothing is registered or recorded for it.</summary>
	[Fact]
	public void Add_AnInvalidDescriptor_FailsTheStartWithEveryProblem_AndRegistersNothing()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, new() { Key = "echo", DefaultPort = 0, DefaultCapacity = 0, LeaseGroup = "No Group" });
		using ServiceProvider provider = services.BuildServiceProvider();

		string failure = StartFailure(provider);
		Assert.Contains("NetTiller feature problem on the seam 'management-capability' (key 'echo'): DefaultPort is not 1 to 65535.", failure, StringComparison.Ordinal);
		Assert.Contains("(key 'echo'): DefaultCapacity is not positive.", failure, StringComparison.Ordinal);
		Assert.Contains("(key 'echo'): LeaseGroup is not", failure, StringComparison.Ordinal);
		Assert.Empty(Registry(provider).Descriptors);
		Assert.Empty(Records(provider.GetRequiredService<FeatureCatalog>().History));
	}

	/// <summary>Verifies that a descriptor whose key breaks the grammar fails the start under a fixed key, so the value is not repeated.</summary>
	/// <param name="key">A key that is no protocol key.</param>
	[Theory]
	[InlineData("Not A Key")]
	[InlineData("")]
	public void Add_ADescriptorWithAnInvalidKey_FailsTheStart_WithoutRepeatingTheKey(string key)
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, Echo(key));
		using ServiceProvider provider = services.BuildServiceProvider();

		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal("invalid-key", finding.Key);
		Assert.StartsWith("Key is not", finding.Text, StringComparison.Ordinal);
		Assert.Empty(Registry(provider).Descriptors);
	}

	/// <summary>Verifies that the protocol of a keyed credential domain is in the registry of that domain only, and that two domains have their own.</summary>
	[Fact]
	public void Add_ThroughAKeyedBuilder_DoesNotTouchTheOtherDomains()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, Echo("loopback"));
		_ = services.AddNetTiller(serviceKey: LAB).AddEndpointProtocol(OWNER, Echo());
		_ = services.AddNetTiller(serviceKey: "spare");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["loopback"], Registry(provider).Descriptors.Select(static item => item.Key));
		Assert.Equal(["echo"], Registry(provider, LAB).Descriptors.Select(static item => item.Key));
		Assert.Empty(Registry(provider, "spare").Descriptors);
		Assert.Equal([null, LAB], Records(provider.GetRequiredService<FeatureCatalog>().Effective).OrderBy(static record => record.Domain, StringComparer.Ordinal).Select(static record => record.Domain));
	}

	/// <summary>Verifies that an update changes the three settings in place, keeps every other member of the descriptor and its place in the registry, and is recorded.</summary>
	[Fact]
	public void Update_ChangesTheSettings_InPlace()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: LAB).AddEndpointProtocol(OWNER, Echo()).AddEndpointProtocol(OWNER, Echo("loopback"));

		_ = builder.UpdateEndpointProtocol(OTHER_OWNER, "ECHO", static options =>
		{
			Assert.Equal((1, null, false), (options.DefaultCapacity, options.LeaseGroup, options.GuardEveryOperation));
			options.DefaultCapacity = 4;
			options.LeaseGroup = EndpointLeaseGroups.Session;
			options.GuardEveryOperation = true;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["echo", "loopback"], Registry(provider, LAB).Descriptors.Select(static item => item.Key));
		DeviceEndpointDescriptor changed = Registry(provider, LAB).Descriptors[0];
		Assert.Equal((4, "session", true, 7), (changed.DefaultCapacity, changed.LeaseGroup, changed.GuardEveryOperation, changed.DefaultPort));
		FeatureRecord record = Assert.Single(Records(provider.GetRequiredService<FeatureCatalog>().History), static item => item.Action == FeatureAction.Updated);
		Assert.Equal(OTHER_OWNER, record.Owner);
		Assert.Empty(Problems(provider));
	}

	/// <summary>Verifies that an update that leaves the descriptor with a problem fails the start and keeps the descriptor as it was.</summary>
	[Fact]
	public void Update_ToAnInvalidSetting_FailsTheStart_AndKeepsTheDescriptor()
	{
		ServiceCollection services = new();
		DeviceEndpointDescriptor descriptor = Echo();

		_ = services.AddNetTiller().AddEndpointProtocol(OWNER, descriptor).UpdateEndpointProtocol(OWNER, "echo", static options => options.DefaultCapacity = 0);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Contains("(key 'echo'): DefaultCapacity is not positive.", StartFailure(provider), StringComparison.Ordinal);
		Assert.Same(descriptor, Assert.Single(Registry(provider).Descriptors));
		Assert.DoesNotContain(Records(provider.GetRequiredService<FeatureCatalog>().History), static item => item.Action == FeatureAction.Updated);
	}

	/// <summary>Verifies that an update of a protocol that the domain does not have is a problem and does not run the change, also when another domain has it.</summary>
	[Fact]
	public void Update_OfAProtocolTheDomainDoesNotHave_IsAProblem_AndDoesNotRunTheChange()
	{
		ServiceCollection services = new();
		bool ran = false;
		_ = services.AddNetTiller(serviceKey: LAB).AddEndpointProtocol(OWNER, Echo());

		_ = services.AddNetTiller().UpdateEndpointProtocol(OWNER, "echo", _ => ran = true);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.False(ran);
		Assert.Contains("There was nothing to update", StartFailure(provider), StringComparison.Ordinal);
	}

	/// <summary>Verifies that a removal takes the protocol of the domain out of the registry and out of force, leaves the other ones, and that the key can be added again.</summary>
	[Fact]
	public void Remove_TakesTheProtocolOfTheDomainOut()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: LAB).AddEndpointProtocol(OWNER, Echo());
		INetTillerBuilder builder = services.AddNetTiller().AddEndpointProtocol(OWNER, Echo()).AddEndpointProtocol(OWNER, Echo("loopback"));

		_ = builder.RemoveEndpointProtocol("Echo");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(["loopback"], Registry(provider).Descriptors.Select(static item => item.Key));
		Assert.False(Registry(provider).TryGet("echo", out _));
		Assert.Equal(["echo"], Registry(provider, LAB).Descriptors.Select(static item => item.Key));
		Assert.False(provider.GetRequiredService<FeatureCatalog>().Has(FeatureSeams.MANAGEMENT_CAPABILITY, "echo"));
		FeatureRecord removed = Assert.Single(Records(provider.GetRequiredService<FeatureCatalog>().History), static item => item.Action == FeatureAction.Removed);
		Assert.Equal("GoldBull.NetTiller.Core", removed.Owner);
		_ = builder.AddEndpointProtocol(OTHER_OWNER, Echo());
		using ServiceProvider again = services.BuildServiceProvider();
		Assert.Equal(["loopback", "echo"], Registry(again).Descriptors.Select(static item => item.Key));
	}

	/// <summary>Verifies that removing a protocol that the domain does not have is information and not a problem.</summary>
	[Fact]
	public void Remove_OfAnAbsentProtocol_IsInformation()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().RemoveEndpointProtocol("echo");
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(Problems(provider));
		Assert.Contains(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == FeatureSeams.MANAGEMENT_CAPABILITY && finding.Severity == FeatureSeverity.Information);
	}

	/// <summary>Verifies the refusal of missing arguments and of names that are no names, which name the parameter.</summary>
	[Fact]
	public void Verbs_RefuseMissingAndInvalidArguments()
	{
		INetTillerBuilder builder = new ServiceCollection().AddNetTiller();

		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(static () => EndpointBuilderExtensions.AddEndpointProtocol(null!, OWNER, Echo())).ParamName);
		Assert.Equal("descriptor", Assert.Throws<ArgumentNullException>(() => builder.AddEndpointProtocol(OWNER, null!)).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentException>(() => builder.AddEndpointProtocol("no owner", Echo())).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(static () => EndpointBuilderExtensions.UpdateEndpointProtocol(null!, OWNER, "echo", static _ => { })).ParamName);
		Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => builder.UpdateEndpointProtocol(null!, "echo", static _ => { })).ParamName);
		Assert.Equal("key", Assert.Throws<ArgumentNullException>(() => builder.UpdateEndpointProtocol(OWNER, null!, static _ => { })).ParamName);
		Assert.Equal("key", Assert.Throws<ArgumentException>(() => builder.UpdateEndpointProtocol(OWNER, "no key", static _ => { })).ParamName);
		Assert.Equal("update", Assert.Throws<ArgumentNullException>(() => builder.UpdateEndpointProtocol(OWNER, "echo", null!)).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(static () => EndpointBuilderExtensions.RemoveEndpointProtocol(null!, "echo")).ParamName);
		Assert.Equal("key", Assert.Throws<ArgumentNullException>(() => builder.RemoveEndpointProtocol(null!)).ParamName);
		Assert.Equal("key", Assert.Throws<ArgumentException>(() => builder.RemoveEndpointProtocol("no key")).ParamName);
	}

	/// <summary>Verifies that the copy an update makes carries every member of the descriptor, so a member that is added later cannot be lost.</summary>
	[Fact]
	public void With_CarriesEveryMemberOfTheDescriptor()
	{
		DeviceEndpointDescriptor descriptor = new()
		{
			Key = "echo",
			DefaultPort = 7,
			Carrier = EndpointCarrier.Channel,
			CarrierService = "echo-service",
			NetworkTransport = EndpointNetworkTransport.Udp,
			RequiresUsername = true,
			AcceptedSecrets = TransportSecretKinds.Token,
			LeaseGroup = "shared",
			DefaultCapacity = 3,
			GuardEveryOperation = true,
			SupportsDeviceDetection = true,
			PayloadRedaction = true,
			TelemetryName = "echo-wire",
			DangerousOperations = ["erase"],
		};
		DeviceEndpointDescriptor plain = Echo();

		DeviceEndpointDescriptor copy = descriptor.With(new() { DefaultCapacity = 3, LeaseGroup = "shared", GuardEveryOperation = true });

		Assert.NotSame(descriptor, copy);
		foreach (PropertyInfo property in typeof(DeviceEndpointDescriptor).GetProperties(BindingFlags.Public | BindingFlags.Instance))
		{
			Assert.False(Equals(property.GetValue(descriptor), property.GetValue(plain)) && property.Name is not (nameof(DeviceEndpointDescriptor.Key) or nameof(DeviceEndpointDescriptor.DefaultPort)), $"Give {property.Name} a value that is not its default, so the copy of it is proved.");
			Assert.Equal(property.GetValue(descriptor), property.GetValue(copy));
		}
	}

	/// <summary>Verifies that the start-up report counts an added endpoint protocol, as it counts every feature in force.</summary>
	[Fact]
	public void Catalog_CountsAnEndpointProtocolAsAFeatureInForce()
	{
		ServiceCollection without = new();
		_ = without.AddNetTiller();
		ServiceCollection with = new();
		_ = with.AddNetTiller().AddEndpointProtocol(OWNER, Echo());
		using ServiceProvider plain = without.BuildServiceProvider();
		using ServiceProvider provider = with.BuildServiceProvider();

		Assert.Equal(plain.GetRequiredService<FeatureCatalog>().Effective.Count + 1, provider.GetRequiredService<FeatureCatalog>().Effective.Count);
		Assert.True(provider.GetRequiredService<FeatureCatalog>().Has(FeatureSeams.MANAGEMENT_CAPABILITY, "echo"));
	}

	/// <summary>Verifies that the public types of the registration carry the experimental mark of the endpoint model.</summary>
	/// <param name="type">The type.</param>
	[Theory]
	[InlineData(typeof(EndpointBuilderExtensions))]
	[InlineData(typeof(IDeviceEndpointRegistry))]
	[InlineData(typeof(EndpointProtocolOptions))]
	public void Types_AreMarkedExperimental(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);

		Assert.Equal("GBNP0003", type.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId);
	}
}
