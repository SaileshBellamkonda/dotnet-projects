// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps;

/// <summary>
/// Tests of the verb that registers the steps of the RESTCONF pack: that a satellite without the RESTCONF protocol of its credential domain fails the start of the host with the fixed text, that a registration is made once, that each credential domain
/// reaches its own client, and that a clash with another package is refused at the call with both packages named.
/// </summary>
public sealed class RestConfStepsRegistrationTests
{
	private const string OWNER = "GoldBull.NetTiller.Protocol.RestConf";

	private const string OTHER_OWNER = "Other.Package.Steps";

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

	private static string[] Owned(RecordingWorkerBuilder builder, string owner, string prefix = "")
	{
		Assert.All(builder.OwnedSteps, step => Assert.Equal(("V1", owner), (step.Version, step.Owner)));
		return [.. builder.OwnedSteps.Select(step => step.Name[prefix.Length..]).Order(StringComparer.Ordinal)];
	}

	#region Builder

	/// <summary>
	/// Verifies that the verb refuses a missing builder with the name of the parameter, before it touches anything.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithoutABuilder_Throws()
	{
		// Act
		ArgumentNullException refused = Assert.Throws<ArgumentNullException>(static () => RestConfWorkflowStepsWorkerBuilderExtensions.AddNetTillerRestConfSteps(null!));

		// Assert
		Assert.Equal("builder", refused.ParamName);
	}

	/// <summary>
	/// Verifies that the constructor of the steps refuses a missing context and a missing client, which the tests reach because the project grants its internals to them.
	/// </summary>
	[Fact]
	public void RestConfSteps_WithoutAContextOrAClient_Throws()
	{
		// Arrange
		DeviceStepContext context = ContextOf();

		// Act
		ArgumentNullException withoutContext = Assert.Throws<ArgumentNullException>(() => new RestConfSteps(null!, new FakeRestConfClient()));
		ArgumentNullException withoutClient = Assert.Throws<ArgumentNullException>(() => new RestConfSteps(context, null!));

		// Assert
		Assert.Equal("context", withoutContext.ParamName);
		Assert.Equal("client", withoutClient.ParamName);
	}

	// The facade makes a context for each resolution of a registration; a probe registered beside the steps hands one out.
	private static DeviceStepContext ContextOf()
	{
		DeviceStepContext? captured = null;
		ServiceCollection services = new();
		_ = services.AddNetTiller(configure: static options => options.Host = RestConfStepHost.HOST);
		_ = services.AddWorkflowWorker(builder => builder.AddContributedSteps<IProbeSteps>("Probe", "Probe.Steps", null, context =>
		{
			captured = context;
			return new ProbeSteps(context, static (_, _) => Task.FromResult(string.Empty));
		}));
		using ServiceProvider own = services.BuildServiceProvider();
		_ = own.GetRequiredService<IProbeSteps>();
		return captured!;
	}

	#endregion

	#region Start-up requirement

	/// <summary>
	/// Verifies that a host that adds the satellite and not the RESTCONF protocol of the pack core fails the start-up validation with the fixed text of the feature requirement, which names the seam and the key, and nothing of the host.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithoutThePackCore_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that a session protocol does not satisfy the requirement: a domain that reaches the device over SSH and not over RESTCONF fails the start the same way.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithOnlyASessionProtocol_FailsStartUpWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseSshProtocol();
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps());

		// Act
		string[] failures = StartUpFailures(services);

		// Assert
		Assert.Equal([MISSING_PROTOCOL], failures);
	}

	/// <summary>
	/// Verifies that the requirement is checked when the options are validated and not when the verb is called, so that the order of the calls does not matter: the host that selects the RESTCONF protocol after it added the satellite passes, and so
	/// does a domain that has no session protocol at all.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithThePackCoreAddedAfterwards_PassesStartUp()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps());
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
	public void AddNetTillerRestConfSteps_ForAKeyedDomain_NeedsTheProtocolOfThatDomain()
	{
		// Arrange
		ServiceCollection other = new();
		_ = other.AddNetTiller().UseRestConfProtocol();
		_ = other.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps("lab"));
		ServiceCollection own = new();
		_ = own.AddNetTiller(serviceKey: "lab").UseRestConfProtocol();
		_ = own.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps("lab"));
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
	/// Verifies that the six steps are registered with the engine under the names and the version of the contract, with the owner of the satellite and without a service key for the default domain, and that the implementation is registered once with the container.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_ForTheDefaultDomain_RegistersTheStepsWithTheOwner()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddNetTillerRestConfSteps();

		// Assert
		Assert.Equal(_names, Owned(builder, OWNER));
		Assert.Empty(builder.UnownedSteps);
		Assert.Equal(1, Count(services, typeof(IRestConfSteps)));
	}

	/// <summary>
	/// Verifies that a service key prefixes the runtime names of the steps and keys the implementation, and that the verb returns the builder it was called on.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_ForAServiceKey_PrefixesTheNamesAndKeysTheImplementation()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		IWorkflowWorkerBuilder returned = builder.AddNetTillerRestConfSteps("lab");

		// Assert
		Assert.Same(builder, returned);
		Assert.Equal(_names, Owned(builder, OWNER, "lab/"));
		Assert.All(builder.OwnedSteps, static step => Assert.StartsWith("lab/RestConf/", step.Name, StringComparison.Ordinal));
		Assert.Equal(1, Count(services, typeof(IRestConfSteps), "lab"));
		Assert.Equal(0, Count(services, typeof(IRestConfSteps)));
	}

	/// <summary>
	/// Verifies that the second call for one builder and one credential domain registers nothing with the engine and no implementation with the container: the only descriptors that it adds are the start-up validation settings that stating the
	/// requirement leaves, the same assignment each time.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_CalledTwiceForOneDomain_RegistersTheStepsOnce()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerRestConfSteps("lab");
		int descriptors = services.Count;

		// Act
		_ = builder.AddNetTillerRestConfSteps("lab");

		// Assert
		Assert.Equal(_names, Owned(builder, OWNER, "lab/"));
		Assert.Equal(1, Count(services, typeof(IRestConfSteps), "lab"));
		Assert.All(services.Skip(descriptors), static descriptor => Assert.Equal("StartupValidatorOptions", descriptor.ServiceType.GenericTypeArguments.Single().Name));
	}

	/// <summary>
	/// Verifies that two credential domains on one builder register the steps once each under their own prefix, although both derive the same telemetry operations, and that a repeat of either adds nothing.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_ForTwoDomainsOfOneBuilder_RegistersEachDomainOnce()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		_ = builder.AddNetTillerRestConfSteps("east");
		_ = builder.AddNetTillerRestConfSteps("west");
		_ = builder.AddNetTillerRestConfSteps("east");

		// Assert
		Assert.Equal(12, builder.OwnedSteps.Count);
		Assert.Equal(6, builder.OwnedSteps.Count(static step => step.Name.StartsWith("east/", StringComparison.Ordinal)));
		Assert.Equal(6, builder.OwnedSteps.Count(static step => step.Name.StartsWith("west/", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies, on the real worker, that two calls of the verb leave a worker that builds: the engine refuses a name and version that is registered twice when the worker is built, so a second registration would fail here.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_CalledTwiceOnTheWorker_LeavesAWorkerThatBuilds()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton(StoreProxy.Create());
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps());
		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		// Assert
		Assert.NotNull(worker);
		Assert.Equal(1, Count(services, typeof(IRestConfSteps)));
	}

	#endregion

	#region Credential domains

	/// <summary>
	/// Verifies that the steps of each credential domain reach the client of that domain: two domains on one container, each with its own client, and a read in each reaches only its own, through the key that prefixes the names of its steps.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Steps_OfTwoDomains_ReachTheirOwnClient()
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

		_ = services.AddWorkflowWorker(static builder => builder.AddNetTillerRestConfSteps("east").AddNetTillerRestConfSteps("west"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		_ = await RestConfStepHost.Steps(provider, "west").GetAsync(new RestConfGetStepRequestV1("a"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		_ = await RestConfStepHost.Steps(provider, "east").GetAsync(new RestConfGetStepRequestV1("b"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		FakeRestConfClient.Call eastCall = Assert.Single(east.Calls);
		FakeRestConfClient.Call westCall = Assert.Single(west.Calls);
		Assert.Equal(("east.example.com", "b"), (eastCall.Target.Host, eastCall.Request!.Path));
		Assert.Equal(("west.example.com", "a"), (westCall.Target.Host, westCall.Request!.Path));
	}

	#endregion

	#region Clash

	/// <summary>
	/// Verifies that another package that names a step with the same telemetry operation is refused at the call, with the names and both owners in the message, whichever package registers first, and that the refused call registers nothing more.
	/// </summary>
	/// <param name="satelliteFirst">Whether the satellite of the pack registers before the other package.</param>
	/// <param name="expected">The message of the refusal.</param>
	[Theory]
	[InlineData(true, "The names 'RestConf/Get' and 'restconf/Get' map to the same telemetry operation 'restconf.get', contributed by the package 'GoldBull.NetTiller.Protocol.RestConf' and by the package 'Other.Package.Steps'. Rename one of them.")]
	[InlineData(false, "The names 'restconf/Get' and 'RestConf/Get' map to the same telemetry operation 'restconf.get', contributed by the package 'Other.Package.Steps' and by the package 'GoldBull.NetTiller.Protocol.RestConf'. Rename one of them.")]
	public void AddNetTillerRestConfSteps_WithAnotherPackageThatDerivesTheSameOperation_IsRefusedNamingBothOwners(bool satelliteFirst, string expected)
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		void AddSatellite() => builder.AddNetTillerRestConfSteps();
		void AddOther() => builder.AddContributedSteps<ILowerCaseGetSteps>("restconf", OTHER_OWNER, null, static _ => new LowerCaseGetSteps());
		Action first = satelliteFirst ? AddSatellite : AddOther;
		Action second = satelliteFirst ? AddOther : AddSatellite;
		first();
		int registered = builder.OwnedSteps.Count;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(second);

		// Assert
		Assert.Equal(expected, refused.Message);
		Assert.Equal(registered, builder.OwnedSteps.Count);
	}

	/// <summary>
	/// Verifies that another package cannot take the pack of the satellite: the message names both owners, and nothing more is registered.
	/// </summary>
	[Fact]
	public void AddContributedSteps_ForThePackOfTheSatellite_IsRefusedForAnotherOwner()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerRestConfSteps();

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => builder.AddContributedSteps<IRestConfElsewhere>("RestConf", OTHER_OWNER, null, static _ => new RestConfElsewhere()));

		// Assert
		Assert.Equal("The pack 'RestConf' is registered by the package 'GoldBull.NetTiller.Protocol.RestConf' and cannot also be registered by the package 'Other.Package.Steps'.", refused.Message);
		Assert.Equal(6, builder.OwnedSteps.Count);
	}

	/// <summary>
	/// Verifies that a service key that a host cannot use for a contribution is refused before the steps are registered: a slash is refused by the Core registration, and a word that first-party work reserves is refused by the facade.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithAKeyThatIsRefused_RegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);

		// Act
		ArgumentException slash = Assert.Throws<ArgumentException>(() => builder.AddNetTillerRestConfSteps("a/b"));
		ArgumentException reserved = Assert.Throws<ArgumentException>(() => builder.AddNetTillerRestConfSteps("NetTiller"));

		// Assert
		Assert.Equal("The service key of a credential domain must not contain '/', because the key is the prefix of the names of the steps and activities of the domain. (Parameter 'serviceKey')", slash.Message);
		Assert.Equal("The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve. (Parameter 'credentialDomain')", reserved.Message);
		Assert.Empty(builder.OwnedSteps);
		Assert.Equal(0, Count(services, typeof(IRestConfSteps), "NetTiller"));
	}

	#endregion

	#region Pack shared with the other engine

	/// <summary>
	/// Verifies that the pack has one owner for the whole host, whichever engine registers the work: after the steps of the satellite are registered, an activity of the pack that the Durable Task satellite registers (the same pack, the owner as a literal
	/// because this project cannot reference that satellite, and another name) is accepted by the registration of the core on the same service collection, and so are the steps of the satellite when the activity was registered first.
	/// </summary>
	/// <param name="satelliteFirst">Whether the steps of the satellite are registered before the activity of the other engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTillerRestConfSteps_WithAnActivityOfThePackUnderTheOwnerOfThePack_IsAcceptedInEitherOrder(bool satelliteFirst)
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		bool engineCalled = false;
		bool AddActivity() => Contributions.TryRegister(services, services, ContributionKind.Activity, "RestConf", OWNER, null, typeof(IActivitiesOfAnotherEngine), [("RestConf/Other", "V1")], () => { engineCalled = true; });

		// Act
		bool accepted;
		if (satelliteFirst)
		{
			_ = builder.AddNetTillerRestConfSteps();
			accepted = AddActivity();
		}
		else
		{
			accepted = AddActivity();
			_ = builder.AddNetTillerRestConfSteps();
		}

		// Assert
		Assert.True(accepted);
		Assert.True(engineCalled);
		Assert.Equal(_names, Owned(builder, OWNER));
	}

	/// <summary>
	/// Verifies that the owner of the pack is the only owner that another engine can register under the pack: an activity of the pack under another owner is refused with both owners named, and the engine is not called.
	/// </summary>
	[Fact]
	public void AddNetTillerRestConfSteps_WithAnActivityOfThePackUnderAnotherOwner_IsRefusedNamingBothOwners()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerRestConfSteps();
		bool engineCalled = false;

		// Act
		InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(services, services, ContributionKind.Activity, "RestConf", OTHER_OWNER, null, typeof(IActivitiesOfAnotherEngine), [("RestConf/Other", "V1")], () => { engineCalled = true; }));

		// Assert
		Assert.Equal("The pack 'RestConf' is registered by the package 'GoldBull.NetTiller.Protocol.RestConf' and cannot also be registered by the package 'Other.Package.Steps'.", refused.Message);
		Assert.False(engineCalled);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies the names that the satellite registers with against fixed values: the pack is the first segment of the step names, and the owner is the full name of the base package of the pack, the assembly of the pack core, which is neither the assembly that
	/// declares the verb nor the assembly of the contracts.
	/// </summary>
	[Fact]
	public void TheNames_AreTheFixedValuesAndTheOwnerIsTheNameOfThePackCoreAssembly()
	{
		// Arrange
		Assembly declaring = typeof(RestConfWorkflowStepsWorkerBuilderExtensions).Assembly;
		Assembly contracts = typeof(IRestConfSteps).Assembly;
		Assembly packCore = typeof(IRestConfClient).Assembly;

		// Act
		string? declaringName = declaring.GetName().Name;
		string? contractsName = contracts.GetName().Name;
		string? packCoreName = packCore.GetName().Name;

		// Assert
		Assert.Equal("RestConf", RestConfStepsNames.PACK);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", RestConfStepsNames.OWNER);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf", packCoreName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps", declaringName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions", contractsName);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.Workflow", typeof(IRestConfSteps).Namespace);
		Assert.Equal("GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps", typeof(RestConfWorkflowStepsWorkerBuilderExtensions).Namespace);
	}

	#endregion

	// The contract of an activity that the Durable Task satellite of the pack registers, as far as the registration of the core is concerned.
	private interface IActivitiesOfAnotherEngine;

	// A step of the pack restconf whose name differs from the one of the satellite only in case: another pack, the same telemetry operation.
	private interface ILowerCaseGetSteps
	{
		[Step(Name = "restconf/Get", Version = "V1")]
		Task<string> GetAsync(string text);
	}

	private sealed class LowerCaseGetSteps : ILowerCaseGetSteps
	{
		public Task<string> GetAsync(string text) => Task.FromResult(text);
	}

	// A step that another package contributes under the pack of the satellite.
	private interface IRestConfElsewhere
	{
		[Step(Name = "RestConf/Elsewhere", Version = "V1")]
		Task<string> ElsewhereAsync(string text);
	}

	private sealed class RestConfElsewhere : IRestConfElsewhere
	{
		public Task<string> ElsewhereAsync(string text) => Task.FromResult(text);
	}

	// A store that is never called: the worker is only built, never started.
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class StoreProxy : DispatchProxy
	{
		public static IWorkflowStore Create() => DispatchProxy.Create<IWorkflowStore, StoreProxy>();

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException("The store is never called: the worker is only built.");
	}
}
