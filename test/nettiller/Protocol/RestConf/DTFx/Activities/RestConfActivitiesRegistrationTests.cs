// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// Tests of the verb that registers the activities of the RESTCONF pack: that a satellite without the RESTCONF protocol of its credential domain fails the start of the host with the fixed text, that a registration is made once, that each credential domain
/// reaches its own client, and that a clash with another package is refused at the call with both packages named.
/// </summary>
public sealed class RestConfActivitiesRegistrationTests
{
	private const string OWNER = "GoldBull.NetTiller.Protocol.RestConf";

	private const string OTHER_OWNER = "Other.Package.Activities";

	private const string MISSING_PROTOCOL = "The NetTiller feature 'restconf' of the seam 'management-capability' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.";

	private static readonly string[] _names = ["RestConf/Delete", "RestConf/Get", "RestConf/GetCapabilities", "RestConf/Patch", "RestConf/Post", "RestConf/Put"];

	private static string[] StartUpFailures(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		OptionsValidationException refused = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
		return [.. refused.Failures];
	}

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(descriptor => descriptor.ServiceType == serviceType && (key is null ? !descriptor.IsKeyedService : descriptor.IsKeyedService && Equals(descriptor.ServiceKey, key)));

	private static string[] Registered(IServiceCollection services, string prefix = "")
	{
		(string Name, string Version)[] creators = RestConfActivityHost.ActivityCreators(services);
		Assert.All(creators, creator => Assert.Equal("V1", creator.Version));
		return [.. creators.Select(creator => creator.Name[prefix.Length..])];
	}

	#region Builder

	/// <summary>
	/// Verifies that the verb refuses a missing builder with the name of the parameter, before it touches anything.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithoutABuilder_Throws()
	{
		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(static () => RestConfDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerRestConfActivities(null!));

		// Assert
		Assert.Equal("builder", refused.ParamName);
	}

	/// <summary>
	/// Verifies that the constructor of the activities refuses a missing context and a missing client, which the tests reach because the project grants its internals to them.
	/// </summary>
	[Fact]
	public void RestConfActivities_WithoutAContextOrAClient_Throws()
	{
		// Arrange
		DeviceActivityContext context = ContextOf();

		// Act
		ArgumentNullException withoutContext = Assert.Throws<ArgumentNullException>(() => new RestConfActivities(null!, new FakeRestConfClient()));
		ArgumentNullException withoutClient = Assert.Throws<ArgumentNullException>(() => new RestConfActivities(context, null!));

		// Assert
		Assert.Equal("context", withoutContext.ParamName);
		Assert.Equal("client", withoutClient.ParamName);
	}

	// The facade makes a context for each resolution of a registration; a probe registered beside the activities hands one out.
	private static DeviceActivityContext ContextOf()
	{
		DeviceActivityContext? captured = null;
		ServiceCollection services = new();
		_ = services.AddNetTiller(configure: static options => options.Host = RestConfActivityHost.HOST);
		_ = services.AddDurableTaskWorker(builder => builder.AddContributedActivities<IProbeActivities>("Probe", "Probe.Activities", null, context =>
		{
			captured = context;
			return new ProbeActivities(context, static _ => Task.FromResult(string.Empty));
		}));
		using ServiceProvider own = services.BuildServiceProvider();
		_ = own.GetRequiredService<IProbeActivities>();
		return captured!;
	}

	#endregion

	#region Start-up requirement

	/// <summary>
	/// Verifies that a host that adds the satellite and not the RESTCONF protocol of the pack core fails the start-up validation with the fixed text of the feature requirement, which names the seam and the key, and nothing of the host.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithoutThePackCore_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that a session protocol does not satisfy the requirement: a domain that reaches the device over SSH and not over RESTCONF fails the start the same way.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithOnlyASessionProtocol_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddNetTiller().UseSshProtocol();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that the requirement is checked when the options are validated and not when the verb is called, so that the order of the calls does not matter: the host that selects the RESTCONF protocol after it added the satellite passes.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithThePackCoreAddedAfterwards_PassesStartUp()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());
		_ = services.AddNetTiller().UseRestConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		Exception? thrown = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that the requirement is stated for the credential domain of the key: the RESTCONF protocol selected for another domain does not satisfy it, and the protocol selected for the domain of the key does.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_ForAKeyedDomain_NeedsTheProtocolOfThatDomain()
	{
		// Arrange
		ServiceCollection other = RestConfActivityHost.NewServices();
		_ = other.AddNetTiller().UseRestConfProtocol();
		_ = other.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("lab"));
		ServiceCollection own = RestConfActivityHost.NewServices();
		_ = own.AddNetTiller(serviceKey: "lab").UseRestConfProtocol();
		_ = own.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("lab"));
		using ServiceProvider provider = own.BuildServiceProvider();

		// Act
		string[] failures = StartUpFailures(other);
		Exception? satisfied = Record.Exception(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
		Assert.Null(satisfied);
	}

	#endregion

	#region Once

	/// <summary>
	/// Verifies that the six activities are registered with the engine under the names and the version of the contract, without a service key for the default domain, and that the implementation is registered once with the container.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_ForTheDefaultDomain_RegistersTheActivitiesOnce()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());

		// Assert
		Assert.Equal(_names, Registered(services));
		Assert.Equal(1, Count(services, typeof(IRestConfActivities)));
	}

	/// <summary>
	/// Verifies that a service key prefixes the runtime names of the activities and keys the implementation, and that the verb returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_ForAServiceKey_PrefixesTheNamesAndKeysTheImplementation()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		IDurableTaskWorkerBuilder? given = null;
		IDurableTaskWorkerBuilder? returned = null;

		// Act
		_ = services.AddDurableTaskWorker(builder =>
		{
			given = builder;
			returned = builder.AddNetTillerRestConfActivities("lab");
		});

		// Assert
		Assert.NotNull(given);
		Assert.Same(given, returned);
		Assert.Equal(_names, Registered(services, "lab/"));
		Assert.All(RestConfActivityHost.ActivityCreators(services), static creator => Assert.StartsWith("lab/RestConf/", creator.Name, StringComparison.Ordinal));
		Assert.Equal(1, Count(services, typeof(IRestConfActivities), "lab"));
		Assert.Equal(0, Count(services, typeof(IRestConfActivities)));
	}

	/// <summary>
	/// Verifies that the second call for one credential domain registers nothing with the engine and no implementation with the container, whether it is made on the same builder or on the builder that a second <c>AddDurableTaskWorker</c> call hands out over
	/// the same collection.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_CalledTwiceForOneDomain_RegistersTheActivitiesOnce()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("lab"));

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("lab").AddNetTillerRestConfActivities("lab"));

		// Assert
		Assert.Equal(_names, Registered(services, "lab/"));
		Assert.Equal(1, Count(services, typeof(IRestConfActivities), "lab"));
	}

	/// <summary>
	/// Verifies that two credential domains are two registrations, each under its own prefix although both derive the same telemetry operations, that a repeat of either adds nothing, and that the worker can be built with both.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_ForTwoDomains_RegistersEachDomainOnceAndLeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();

		// Act
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("east").AddNetTillerRestConfActivities("west").AddNetTillerRestConfActivities("east"));
		List<IHostedService> hosted = RestConfActivityHost.BuildWorker(services);

		// Assert
		(string Name, string Version)[] creators = RestConfActivityHost.ActivityCreators(services);
		Assert.Equal(12, creators.Length);
		Assert.Equal(6, creators.Count(static creator => creator.Name.StartsWith("east/", StringComparison.Ordinal)));
		Assert.Equal(6, creators.Count(static creator => creator.Name.StartsWith("west/", StringComparison.Ordinal)));
		Assert.NotEmpty(hosted);
	}

	/// <summary>
	/// Verifies, on the real worker, that two calls of the verb leave a worker that builds: the engine keeps both of a name and version that is registered twice and refuses them when the worker is built, so a second registration would fail here.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_CalledTwiceOnTheWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());

		// Act
		List<IHostedService> hosted = RestConfActivityHost.BuildWorker(services);

		// Assert
		Assert.NotEmpty(hosted);
		Assert.Equal(_names, Registered(services));
	}

	#endregion

	#region Credential domains

	/// <summary>
	/// Verifies that the activities of each credential domain reach the client of that domain: two domains on one container, each with its own client, and a read in each reaches only its own, through the key that prefixes the names of its activities.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Activities_OfTwoDomains_ReachTheirOwnClient()
	{
		// Arrange
		FakeRestConfClient east = new();
		FakeRestConfClient west = new();
		ServiceCollection services = new();
		foreach ((string key, FakeRestConfClient client) in new[] { ("east", east), ("west", west) })
		{
			_ = services.AddNetTiller(options => options.Host = $"{key}.example.com", key).UseRestConfProtocol();
			_ = services.AddKeyedSingleton<IRestConfClient>(key, client);
		}

		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("east").AddNetTillerRestConfActivities("west"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = await RestConfActivityHost.Activities(provider, "west").GetAsync(new RestConfGetActivityRequestV1("a")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = await RestConfActivityHost.Activities(provider, "east").GetAsync(new RestConfGetActivityRequestV1("b")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		FakeRestConfClient.Call eastCall = Assert.Single(east.Calls);
		FakeRestConfClient.Call westCall = Assert.Single(west.Calls);
		Assert.Equal(("east.example.com", "b"), (eastCall.Target.Host, eastCall.Request!.Path));
		Assert.Equal(("west.example.com", "a"), (westCall.Target.Host, westCall.Request!.Path));
	}

	#endregion

	#region Clash

	/// <summary>
	/// Verifies that another package that names an activity with the same telemetry operation is refused at the call, with the names and both owners in the message, whichever package registers first, and that the refused call registers nothing more.
	/// </summary>
	/// <param name="satelliteFirst">Whether the satellite of the pack registers before the other package.</param>
	/// <param name="expected">The message of the refusal.</param>
	[Theory]
	[InlineData(true, "The names 'RestConf/Get' and 'restconf/Get' map to the same telemetry operation 'restconf.get', contributed by the package 'GoldBull.NetTiller.Protocol.RestConf' and by the package 'Other.Package.Activities'. Rename one of them.")]
	[InlineData(false, "The names 'restconf/Get' and 'RestConf/Get' map to the same telemetry operation 'restconf.get', contributed by the package 'Other.Package.Activities' and by the package 'GoldBull.NetTiller.Protocol.RestConf'. Rename one of them.")]
	public void AddNetTillerRestConfActivities_WithAnotherPackageThatDerivesTheSameOperation_IsRefusedNamingBothOwners(bool satelliteFirst, string expected)
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		static void AddSatellite(IDurableTaskWorkerBuilder builder) => builder.AddNetTillerRestConfActivities();
		static void AddOther(IDurableTaskWorkerBuilder builder) => builder.AddContributedActivities<ILowerCaseGetActivities>("restconf", OTHER_OWNER, null, static _ => new LowerCaseGetActivities());
		_ = services.AddDurableTaskWorker(satelliteFirst ? AddSatellite : AddOther);
		int registered = RestConfActivityHost.ActivityCreators(services).Length;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(satelliteFirst ? AddOther : AddSatellite));

		// Assert
		Assert.Equal(expected, refused.Message);
		Assert.Equal(registered, RestConfActivityHost.ActivityCreators(services).Length);
	}

	/// <summary>
	/// Verifies that another package cannot take the pack of the satellite: the message names both owners, and nothing more is registered.
	/// </summary>
	[Fact]
	public void AddContributedActivities_ForThePackOfTheSatellite_IsRefusedForAnotherOwner()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(static builder => builder.AddContributedActivities<IRestConfElsewhere>("RestConf", OTHER_OWNER, null, static _ => new RestConfElsewhere())));

		// Assert
		Assert.Equal("The pack 'RestConf' is registered by the package 'GoldBull.NetTiller.Protocol.RestConf' and cannot also be registered by the package 'Other.Package.Activities'.", refused.Message);
		Assert.Equal(_names, Registered(services));
	}

	/// <summary>
	/// Verifies that an activity that the host registered under the same name and version is refused at the call, and that the message says that the other side is another package or the host, because the engine records no owner for it.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithTheSameNameRegisteredByTheHost_IsRefusedAtTheCall()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddAnnotatedActivitiesFromInterface<IRestConfActivities>());

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities()));

		// Assert
		Assert.StartsWith("The activity 'RestConf/", refused.Message, StringComparison.Ordinal);
		Assert.EndsWith("' (version 'V1') is contributed twice: by the package 'GoldBull.NetTiller.Protocol.RestConf' and by another package or by the host. Rename one of them, or register only one.", refused.Message, StringComparison.Ordinal);
		Assert.Equal(0, Count(services, typeof(IRestConfActivities)));
	}

	/// <summary>
	/// Verifies that a service key that a host cannot use for a contribution is refused before the activities are registered: a slash is refused by the Core registration, and a word that first-party work reserves is refused by the facade.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithAKeyThatIsRefused_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();

		// Act
		ArgumentException slash = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("a/b")));
		ArgumentException reserved = Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities("NetTiller")));

		// Assert
		Assert.Equal("The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain. (Parameter 'serviceKey')", slash.Message);
		Assert.Equal("The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve. (Parameter 'credentialDomain')", reserved.Message);
		Assert.Empty(RestConfActivityHost.ActivityCreators(services));
		Assert.Equal(0, Count(services, typeof(IRestConfActivities), "NetTiller"));
	}

	#endregion

	#region Pack shared with the other engine

	/// <summary>
	/// Verifies that the pack has one owner for the whole host, whichever engine registers the work: after the activities of the satellite are registered, a step of the pack that the workflow satellite registers (the same pack, the owner of the pack as a fixed
	/// literal because this project cannot reference that satellite, and another name) is accepted by the registration of the core on the same service collection, and so are the activities of the satellite when the step was registered first.
	/// </summary>
	/// <param name="satelliteFirst">Whether the activities of the satellite are registered before the step of the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerRestConfActivities_WithAStepOfThePackUnderTheOwnerOfThePack_IsAcceptedInEitherOrder(bool satelliteFirst)
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		bool engineCalled = false;
		bool AddStep() => Contributions.TryRegister(services, new object(), ContributionKind.Step, "RestConf", OWNER, null, typeof(IStepsOfAnotherEngine), [("RestConf/Other", "V1")], () => { engineCalled = true; });

		// Act
		bool accepted;
		if (satelliteFirst)
		{
			_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());
			accepted = AddStep();
		}
		else
		{
			accepted = AddStep();
			_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());
		}

		// Assert
		Assert.True(accepted);
		Assert.True(engineCalled);
		Assert.Equal(_names, Registered(services));
	}

	/// <summary>
	/// Verifies that the owner of the pack is the only owner that another engine can register under the pack: a step of the pack under another owner is refused with both owners named, and the engine is not called.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfActivities_WithAStepOfThePackUnderAnotherOwner_IsRefusedNamingBothOwners()
	{
		// Arrange
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerRestConfActivities());
		bool engineCalled = false;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(services, new object(), ContributionKind.Step, "RestConf", OTHER_OWNER, null, typeof(IStepsOfAnotherEngine), [("RestConf/Other", "V1")], () => { engineCalled = true; }));

		// Assert
		Assert.Equal("The pack 'RestConf' is registered by the package 'GoldBull.NetTiller.Protocol.RestConf' and cannot also be registered by the package 'Other.Package.Activities'.", refused.Message);
		Assert.False(engineCalled);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies the names that the satellite registers with against fixed values: the pack is the first segment of the activity names, and the owner is the full name of the base package of the pack, the assembly of the pack core, which is neither the assembly that
	/// declares the verb nor the assembly of the contracts.
	/// </summary>
	[Fact]
	public void TheNames_AreTheFixedValuesAndTheOwnerIsTheNameOfThePackCoreAssembly()
	{
		// Arrange
		Assembly declaring = typeof(RestConfDTFxActivitiesDurableTaskWorkerBuilderExtensions).Assembly;
		Assembly contracts = typeof(IRestConfActivities).Assembly;
		Assembly packCore = typeof(IRestConfClient).Assembly;

		// Act
		string? declaringName = declaring.GetName().Name;
		string? contractsName = contracts.GetName().Name;
		string? packCoreName = packCore.GetName().Name;

		// Assert
		Assert.Equal("RestConf", RestConfActivitiesNames.PACK);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", RestConfActivitiesNames.OWNER);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", packCoreName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities", declaringName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions", contractsName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.DTFx", typeof(IRestConfActivities).Namespace);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities", typeof(RestConfDTFxActivitiesDurableTaskWorkerBuilderExtensions).Namespace);
	}

	#endregion

	// The contract of a step that the workflow satellite of the pack registers, as far as the registration of the core is concerned.
	private interface IStepsOfAnotherEngine;

	// An activity of the pack restconf whose name differs from the one of the satellite only in case: another pack, the same telemetry operation.
	private interface ILowerCaseGetActivities
	{
		[Activity(Name = "restconf/Get", Version = "V1")]
		Task<string> GetAsync(string text);
	}

	private sealed class LowerCaseGetActivities : ILowerCaseGetActivities
	{
		public Task<string> GetAsync(string text) => Task.FromResult(text);
	}

	// An activity that another package contributes under the pack of the satellite.
	private interface IRestConfElsewhere
	{
		[Activity(Name = "RestConf/Elsewhere", Version = "V1")]
		Task<string> ElsewhereAsync(string text);
	}

	private sealed class RestConfElsewhere : IRestConfElsewhere
	{
		public Task<string> ElsewhereAsync(string text) => Task.FromResult(text);
	}
}
