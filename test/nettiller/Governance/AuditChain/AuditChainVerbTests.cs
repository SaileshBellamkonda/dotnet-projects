// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of the verbs that add a hash-chained audit to the governance of a container and remove it: what they record in the feature log (one record, their own, never one that the core owns), what they register (the options of the package, bound from their
/// configuration section and validated at the start of the host, the validator, the sink and its status, each as a descriptor of its own, with no instance and no type of the core but the sink contract), what a removal takes out (exactly those registrations and
/// nothing another package registered) and what a second call, a call from a keyed builder, a validator or a sink of another package, a removal followed by an addition and a key that another package holds do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it; the tests dispose the container.")]
public sealed class AuditChainVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.AuditChain";

	private static readonly string[] _registeredTypes =
	[
		"ChainRegistrations",
		"HashChainedAuditSink",
		"IAuditChainStatus",
		"IAuditSink",
		"IConfigureOptions<AuditChainOptions>",
		"IConfigureOptions<StartupValidatorOptions>",
		"IOptionsChangeTokenSource<AuditChainOptions>",
		"IValidateOptions<AuditChainOptions>",
	];

	private const string KEY = "hash-chained-audit";

	private const string ANOTHER_DESTINATION = "The hash-chained audit is already in force with another destination or another head; this call changes nothing and the first call stays in force.";

	private const string SECTION = "NetTiller:Governance:AuditChain";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static Stream NewDestination() => new MemoryStream();

	// Delegates of an instance method are made anew by each conversion of the method group (a static method's is cached): two that are equal and are not the same object.
	private sealed class Opener
	{
		private int _opened;

		internal int Opened => Volatile.Read(ref _opened);

		internal MemoryStream Open()
		{
			_ = Interlocked.Increment(ref _opened);
			return new MemoryStream();
		}
	}

	private static string NameOf(Type type) => type.IsGenericType ? type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)] + "<" + string.Join(',', type.GetGenericArguments().Select(NameOf)) + ">" : type.Name;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static IHost HostWith(Dictionary<string, string?> settings, string? domain = null) =>
		Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
			.ConfigureServices((_, services) => services.AddNetTiller(serviceKey: domain).ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination)))
			.Build();

	private static int CountOf<T>(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(T));

	private static int RecordsOf(IServiceCollection services) => CatalogOf(services).History.Count;

	private static (FeatureAction Action, string Owner)[] HistoryOf(FeatureCatalog catalog) => [.. catalog.History.Where(static record => record.Key == KEY).Select(static record => (record.Action, record.Owner))];

	private static void AssertOneSetOfRegistrations(IServiceCollection services)
	{
		Assert.Equal(1, CountOf<IValidateOptions<AuditChainOptions>>(services));
		Assert.Equal(1, CountOf<IConfigureOptions<AuditChainOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<AuditChainOptions>>(services));
	}

	#region AddHashChainedAudit

	/// <summary>
	/// Verifies that the verb returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IGovernanceBuilder? scope = null;
		IGovernanceBuilder? returned = null;

		// Act
		_ = services.AddNetTiller().ConfigureGovernance(governance =>
		{
			scope = governance;
			returned = governance.AddHashChainedAudit(NewDestination);
		});

		// Assert
		Assert.NotNull(scope);
		Assert.Same(scope, returned);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing scope.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WithoutABuilder_Throws()
	{
		// Arrange
		IGovernanceBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder!.AddHashChainedAudit(NewDestination));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the verb records one addition on the governance seam, for the whole container, under the full name of the assembly of the package as owner, and no finding.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_RecordsOneAdditionOnTheGovernanceSeamForTheWholeContainerWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord record = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal("governance", record.Seam);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal("GoldBull.NetTiller.Governance.AuditChain", record.Owner);
		Assert.Equal(typeof(AuditChainOptions).Assembly.GetName().Name, record.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the verb writes exactly one record to the feature log: it adds no audit sink and no other item, because each of them would be a record of its own.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WritesNoRecordButItsOwn()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		int before = RecordsOf(services);

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Assert
		Assert.Equal(before + 1, RecordsOf(services));
	}

	/// <summary>
	/// Verifies that the verb adds exactly eight registrations, each as a descriptor of its own: the binding of the section, the change-token source of the binding, the registration that validates the options when the host starts, the validator, the sink under its
	/// own type, the sink contract and the status of the chain (the last three as factories that make one shared instance), and the record that the verb keeps of them; no descriptor holds an instance but that record, and no type of NetTiller.Core is added but the
	/// contract of the sink that the verb exists to fill.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_RegistersTheOptionsTheValidatorAndTheSinkAndNothingElse()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));
		ServiceDescriptor[] descriptors = [.. services.Where(descriptor => !before.Contains(descriptor))];

		// Assert
		AssertOneSetOfRegistrations(services);
		Assert.Equal(8, descriptors.Length);
		Assert.Equal(
			_registeredTypes,
			descriptors.Select(static descriptor => NameOf(descriptor.ServiceType)).Order(StringComparer.Ordinal));
		Assert.All(descriptors.Where(static descriptor => descriptor.ServiceType.Assembly == typeof(HashChainedAuditSink).Assembly || descriptor.ServiceType == typeof(IAuditSink)), static descriptor => Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime));
		ServiceDescriptor marker = Assert.Single(descriptors, static descriptor => descriptor.ImplementationInstance is not null);
		Assert.Equal(typeof(ChainRegistrations), marker.ServiceType);
		Assert.IsType<ChainRegistrations>(marker.ImplementationInstance);
		Assert.Equal([typeof(AuditChainOptionsValidator)], descriptors.Select(static descriptor => descriptor.ImplementationType).OfType<Type>());
		Assert.All(descriptors.Where(static descriptor => descriptor.ServiceType == typeof(IAuditSink) || descriptor.ServiceType == typeof(HashChainedAuditSink) || descriptor.ServiceType == typeof(IAuditChainStatus)), static descriptor => Assert.NotNull(descriptor.ImplementationFactory));
	}

	/// <summary>
	/// Verifies what the registrations leave to everyone: on a collection where nothing registered the options before, the verb's registrations and their removal leave the open generic services of the options and the startup validator in place, because other
	/// packages share them, and a second registration on the same collection adds nothing.
	/// </summary>
	[Fact]
	public void RegisterChain_OnABareCollection_SharesTheOptionsServicesAndRegistersOnce()
	{
		// Arrange
		ServiceCollection services = new();
		AuditChainBuilderExtensions.RegisterChain(services, NewDestination, AuditChainHead.Genesis);
		int registered = services.Count;

		// Act
		AuditChainBuilderExtensions.RegisterChain(services, NewDestination, AuditChainHead.Genesis);
		int afterSecond = services.Count;
		AuditChainBuilderExtensions.UnregisterChain(services);

		// Assert
		Assert.Equal(registered, afterSecond);
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IOptions<>));
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IStartupValidator));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IAuditSink) || descriptor.ServiceType == typeof(ChainRegistrations));
	}

	/// <summary>
	/// Verifies that the sink contract and the status resolve to one instance, which the container makes from the options of the container, and that the instance is a sink of the package and is the one registered under its own type.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_MakesOneInstanceForTheSinkAndTheStatus()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IAuditSink sink = provider.GetRequiredService<IAuditSink>();
		IAuditChainStatus status = provider.GetRequiredService<IAuditChainStatus>();
		HashChainedAuditSink own = provider.GetRequiredService<HashChainedAuditSink>();

		// Assert
		Assert.Same(sink, status);
		Assert.Same(own, sink);
		Assert.Equal(AuditChainHead.Genesis, status.Head);
	}

	/// <summary>
	/// Verifies that the verb does not open the destination: not when it is called, not when the container is built, not when the sink is resolved.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_DoesNotOpenTheDestinationBeforeTheFirstRecord()
	{
		// Arrange
		int opened = 0;
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(() =>
		{
			opened++;
			return new MemoryStream();
		}));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
		_ = provider.GetRequiredService<IAuditSink>();

		// Assert
		Assert.Equal(0, opened);
	}

	/// <summary>
	/// Verifies that the verb registers the sink itself and writes no record that the core owns: the feature log holds the one record of the chain, under the owner and the key of this package, and no record of an audit sink of the core; the sink is not
	/// found by the types of the core's own verbs.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WritesNoRecordThatTheCoreOwns()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord[] governanceRecords = [.. catalog.History.Where(static record => record.Seam == "governance")];

		// Assert
		FeatureRecord record = Assert.Single(governanceRecords);
		Assert.Equal(KEY, record.Key);
		Assert.Equal(PACKAGE, record.Owner);
		Assert.DoesNotContain(catalog.History, static record => record.Key.StartsWith("audit-sink", StringComparison.Ordinal));
		Assert.DoesNotContain(catalog.Effective, static record => record.Owner == "GoldBull.NetTiller.Core" && record.Key.StartsWith("audit-sink", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a second call from the same builder changes nothing: one record, one validator, one binding.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_CalledTwice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).AddHashChainedAudit(NewDestination));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		AssertOneSetOfRegistrations(services);
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the audit applies to every credential domain, not a problem, and that the options are the ones without a name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndBindsTheOptionsWithoutAName()
	{
		// Arrange
		Dictionary<string, string?> settings = new() { [SECTION + ":MaxPendingRecords"] = "2048" };
		using IHost host = HostWith(settings, domain: "lab");

		// Act
		await host.StartAsync(Ct);
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings);
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(2048, host.Services.GetRequiredService<IOptions<AuditChainOptions>>().Value.MaxPendingRecords);
	}

	/// <summary>
	/// Verifies that the option is bound from the section below the governance section of NetTiller.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_BindsTheSectionBelowNetTillerGovernance()
	{
		// Arrange
		Dictionary<string, string?> settings = new() { ["NetTiller:Governance:AuditChain:MaxPendingRecords"] = "2048" };
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		AuditChainOptions options = host.Services.GetRequiredService<IOptions<AuditChainOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(2048, options.MaxPendingRecords);
	}

	/// <summary>
	/// Verifies that the same option name in the neighbouring sections (the section of NetTiller itself, the governance section itself and the sections of the other governance packages) is not read; each neighbour holds a value of its own.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_DoesNotReadTheNeighbouringSections()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			["NetTiller:MaxPendingRecords"] = "11",
			["NetTiller:AuditChain:MaxPendingRecords"] = "12",
			["NetTiller:Governance:MaxPendingRecords"] = "13",
			["NetTiller:Governance:PolicyEngine:MaxPendingRecords"] = "14",
			["AuditChain:MaxPendingRecords"] = "15",
			["NetTiller:Governance:AuditChain2:MaxPendingRecords"] = "16",
			["NetTiller:Governance:DenyLists:MaxPendingRecords"] = "17",
			["NetTiller:Governance:Approval:MaxPendingRecords"] = "18",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		AuditChainOptions options = host.Services.GetRequiredService<IOptions<AuditChainOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(1024, options.MaxPendingRecords);
	}

	/// <summary>
	/// Verifies that a host with nothing configured starts with the default of the option.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_WithNothingConfigured_StartsTheHostWithTheDefault()
	{
		// Arrange
		using IHost host = HostWith([]);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		AuditChainOptions options = host.Services.GetRequiredService<IOptions<AuditChainOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
		Assert.Equal(1024, options.MaxPendingRecords);
	}

	/// <summary>
	/// Verifies that an invalid value in the configuration fails the start of the host, with the message of the validator and nothing else, whatever the value.
	/// </summary>
	/// <param name="value">The configured text.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("0")]
	[InlineData("-1")]
	[InlineData("65537")]
	[InlineData("2147483647")]
	public async Task AddHashChainedAudit_WithAnInvalidConfiguredValue_FailsTheStartOfTheHost(string value)
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?> { [$"{SECTION}:MaxPendingRecords"] = value });

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("MaxPendingRecords must be from 1 to 65536.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the audit, the call is a problem of the feature log that names this package, and it adds no service at all.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WhenAnotherPackageHoldsTheKey_RecordsAProblemAndAddsNoService()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		HashSet<ServiceDescriptor> before = [.. services];
		_ = builder.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("Contoso.Other", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies that adding the audit again after a removal registers everything once, not twice: the options, their binding, their validator, the sink and its status are one set however often the audit is added, removed and added again, and the log shows the
	/// three actions of this package.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_AfterARemoval_RegistersEverythingOnlyOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE), (FeatureAction.Added, PACKAGE)], HistoryOf(catalog));
		AssertOneSetOfRegistrations(services);
		Assert.Equal(1, CountOf<IAuditSink>(services));
		Assert.Equal(1, CountOf<IAuditChainStatus>(services));
		Assert.Equal(1, CountOf<HashChainedAuditSink>(services));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the audit that is added again after a removal is a new chain over the destination of the second call: the first factory is never used, the second is, and the sink that the container makes is not the first one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_AfterARemoval_WritesToTheDestinationOfTheSecondCall()
	{
		// Arrange
		ScriptedStream first = new();
		ScriptedStream second = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(() => first).RemoveHashChainedAudit().AddHashChainedAudit(() => second));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		await provider.GetRequiredService<IAuditSink>().WriteAsync(ChainFixtures.Baseline, Ct);

		// Assert
		Assert.Empty(first.ToArray());
		Assert.Single(ChainFixtures.Lines(second));
	}

	/// <summary>
	/// Verifies that a second call with another destination is a problem of the feature log, and the first call stays in force: the problem is recorded on the governance seam under the key of the audit and the owner of the package, with a fixed text that names no value, a
	/// problem is what fails the start of the host, the registrations are those of the first call and one record of the feature log is the first call's, and the factory of the second call is never used.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_CalledAgainWithAnotherDestination_RecordsAProblemAndTheFirstStaysInForce()
	{
		// Arrange
		ScriptedStream first = new();
		ScriptedStream other = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(() => first).AddHashChainedAudit(() => other));
		FeatureCatalog catalog = CatalogOf(services);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		await provider.GetRequiredService<IAuditSink>().WriteAsync(ChainFixtures.Baseline, Ct);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(FeatureSeams.GOVERNANCE, problem.Seam);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(ANOTHER_DESTINATION, problem.Text);
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Equal("0", ChainFixtures.ValueOf(Assert.Single(ChainFixtures.Lines(first)), "index"));
		Assert.Empty(other.ToArray());
		AssertOneSetOfRegistrations(services);
		Assert.Equal(1, CountOf<IAuditSink>(services));
	}

	/// <summary>
	/// Verifies that a second call with the same destination and another head is a problem too, whichever overload comes first, and that the first call stays in force: the head that the first call gave is the head that the chain starts from.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_CalledAgainWithTheSameDestinationAndAnotherHead_RecordsAProblemAndTheFirstStaysInForce()
	{
		// Arrange
		ScriptedStream destination = new();
		Func<Stream> open = () => destination;
		AuditChainHead head = new(4, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2");
		ServiceCollection withTheHeadSecond = new();
		_ = withTheHeadSecond.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = withTheHeadSecond.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(open).AddHashChainedAudit(open, head));
		ServiceCollection withTheHeadFirst = new();
		_ = withTheHeadFirst.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = withTheHeadFirst.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(open, head).AddHashChainedAudit(open));
		FeatureCatalog second = CatalogOf(withTheHeadSecond);
		FeatureCatalog first = CatalogOf(withTheHeadFirst);
		using ServiceProvider provider = withTheHeadFirst.BuildServiceProvider();

		// Act
		IAuditChainStatus status = provider.GetRequiredService<IAuditChainStatus>();

		// Assert
		Assert.Equal(ANOTHER_DESTINATION, Assert.Single(second.OpenProblems).Text);
		Assert.Equal(ANOTHER_DESTINATION, Assert.Single(first.OpenProblems).Text);
		Assert.Equal(head, status.Head);
		AssertOneSetOfRegistrations(withTheHeadSecond);
		AssertOneSetOfRegistrations(withTheHeadFirst);
	}

	/// <summary>
	/// Verifies that a second call with the same destination (the same delegate) and the same head is a call that changes nothing and says nothing: no finding, one record, one set of registrations, whichever overload makes the second call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public void AddHashChainedAudit_CalledAgainWithTheSameDestinationAndTheSameHead_ChangesNothingAndSaysNothing()
	{
		// Arrange
		AuditChainHead head = new(4, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2");
		ServiceCollection genesis = new();
		_ = genesis.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).AddHashChainedAudit(NewDestination, AuditChainHead.Genesis).AddHashChainedAudit(NewDestination));
		ServiceCollection continued = new();
		_ = continued.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(NewDestination, head).AddHashChainedAudit(NewDestination, new AuditChainHead(4, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2")));
		Opener opener = new();
		ServiceCollection ofAnInstance = new();
		_ = ofAnInstance.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(opener.Open).AddHashChainedAudit(opener.Open));

		// Act
		FeatureCatalog genesisCatalog = CatalogOf(genesis);
		FeatureCatalog continuedCatalog = CatalogOf(continued);
		FeatureCatalog instanceCatalog = CatalogOf(ofAnInstance);

		// Assert
		Assert.Empty(genesisCatalog.Findings);
		Assert.Empty(continuedCatalog.Findings);
		Assert.Empty(instanceCatalog.Findings);
		Assert.Single(genesisCatalog.History, static record => record.Key == KEY);
		Assert.Single(continuedCatalog.History, static record => record.Key == KEY);
		AssertOneSetOfRegistrations(genesis);
		AssertOneSetOfRegistrations(continued);
		AssertOneSetOfRegistrations(ofAnInstance);
		Assert.Equal(0, opener.Opened);
	}

	/// <summary>
	/// Verifies that the problem of a second call with another destination fails the start of the host, as every problem of the feature log does, so that a host that made two different choices learns it when it starts and not when its audit turns out to be in the wrong place.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_CalledAgainWithAnotherDestination_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).AddHashChainedAudit(static () => new MemoryStream())))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Contains(failure.Failures, static text => text.Contains(KEY, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the overload that hands over a head continues the chain from it: the first record that the container writes has the index that is the count and follows the hash.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddHashChainedAudit_WithAHead_ContinuesTheChainFromIt()
	{
		// Arrange
		ScriptedStream destination = new();
		AuditChainHead head = new(4, "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2");
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddHashChainedAudit(() => destination, head));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		await provider.GetRequiredService<IAuditSink>().WriteAsync(ChainFixtures.Baseline, Ct);
		string line = Assert.Single(ChainFixtures.Lines(destination));

		// Assert
		Assert.Equal("4", ChainFixtures.ValueOf(line, "index"));
		Assert.Equal(head.Hash, ChainFixtures.ValueOf(line, "previousHash"));
		Assert.Equal(5, provider.GetRequiredService<IAuditChainStatus>().Head.Count);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing destination and a missing head, with the name of the parameter, and registers nothing and records nothing before it refuses.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WithoutADestinationOrAHead_ThrowsAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];
		int records = RecordsOf(services);
		AuditChainHead? head = null;
		Func<Stream>? destination = null;

		// Act
		ArgumentNullException noDestination = Assert.Throws<ArgumentNullException>(() => nettiller.ConfigureGovernance(governance => governance.AddHashChainedAudit(destination!)));
		ArgumentNullException noDestinationWithHead = Assert.Throws<ArgumentNullException>(() => nettiller.ConfigureGovernance(governance => governance.AddHashChainedAudit(destination!, AuditChainHead.Genesis)));
		ArgumentNullException noHead = Assert.Throws<ArgumentNullException>(() => nettiller.ConfigureGovernance(governance => governance.AddHashChainedAudit(NewDestination, head!)));

		// Assert
		Assert.Equal("destination", noDestination.ParamName);
		Assert.Equal("destination", noDestinationWithHead.ParamName);
		Assert.Equal("continueFrom", noHead.ParamName);
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
		Assert.Equal(records, RecordsOf(services));
	}

	/// <summary>
	/// Verifies that a validator of the same options that another package registered earlier does not stand in for the validator of this package: the call still registers its own validator, the binding and the change-token source once, so both
	/// validators run.
	/// </summary>
	[Fact]
	public void AddHashChainedAudit_WhenAnotherValidatorOfTheOptionsIsRegistered_StillRegistersItsOwnValidatorAndTheBindingOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = services.AddSingleton<IValidateOptions<AuditChainOptions>>(new ForeignValidator());

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Assert
		Assert.Equal(1, CountOf<IConfigureOptions<AuditChainOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<AuditChainOptions>>(services));
		Assert.Equal(2, CountOf<IValidateOptions<AuditChainOptions>>(services));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<AuditChainOptions>) && descriptor.ImplementationType == typeof(AuditChainOptionsValidator));
	}

	#endregion

	#region RemoveHashChainedAudit

	/// <summary>
	/// Verifies that the removal returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IGovernanceBuilder? scope = null;
		IGovernanceBuilder? returned = null;

		// Act
		_ = services.AddNetTiller().ConfigureGovernance(governance =>
		{
			scope = governance;
			returned = governance.RemoveHashChainedAudit();
		});

		// Assert
		Assert.NotNull(scope);
		Assert.Same(scope, returned);
	}

	/// <summary>
	/// Verifies that the removal refuses a missing scope.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_WithoutABuilder_Throws()
	{
		// Arrange
		IGovernanceBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder!.RemoveHashChainedAudit());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the removal of the audit that was added takes the record out of force with this package as the actor, is neither a problem nor information, and takes out exactly what the addition registered: the collection is again the collection that it was
	/// before the addition, descriptor for descriptor and in the same order.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_AfterTheAuditWasAdded_RecordsTheRemovalAndTakesOutExactlyWhatTheAdditionRegistered()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));
		int added = services.Count - before.Length;

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(8, added);
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(before, services);
		Assert.Equal(0, CountOf<IAuditSink>(services));
	}

	/// <summary>
	/// Verifies that adding, removing, adding and removing the audit leaves the collection as it was, and that the log holds the four actions.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_AfterAddRemoveAdd_LeavesTheCollectionAsItWas()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).RemoveHashChainedAudit().AddHashChainedAudit(NewDestination).RemoveHashChainedAudit());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before, services);
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE), (FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal leaves what other packages registered: a validator of the same options, a sink that another package registered directly, and the options services that the container shares, whichever came first; the descriptors of the host are the
	/// same objects after the removal.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_LeavesWhatAnotherPackageRegistered()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		ForeignValidator validator = new();
		TrivialSink sink = new();
		_ = services.AddSingleton<IValidateOptions<AuditChainOptions>>(validator);
		_ = services.AddSingleton<IAuditSink>(sink);
		ServiceDescriptor[] foreign = [.. services.Where(static descriptor => descriptor.ImplementationInstance is ForeignValidator or TrivialSink)];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());

		// Assert
		Assert.Equal(2, foreign.Length);
		Assert.All(foreign, descriptor => Assert.Contains(services, candidate => ReferenceEquals(candidate, descriptor)));
		Assert.Same(validator, Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<AuditChainOptions>)).ImplementationInstance);
		Assert.Same(sink, Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IAuditSink)).ImplementationInstance);
	}

	/// <summary>
	/// Verifies that the removal when no audit is in force records the information that there was nothing to remove, never a problem, adds no record to the history and registers nothing.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_WhenNoAuditIsInForce_RecordsInformationAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Equal("governance", finding.Seam);
		Assert.Contains("nothing to remove", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(catalog.History, static record => record.Key == KEY);
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies that a second removal in a row records the information that there was nothing to remove, because the first one took the audit out of force.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_Twice_FindsNothingToRemoveTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).RemoveHashChainedAudit().RemoveHashChainedAudit());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Contains("nothing to remove", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal from a keyed builder is information that it applies to every credential domain, besides the information that there was nothing to remove, and never a problem.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_FromAKeyedBuilder_SaysItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding[] findings = [.. catalog.Findings];

		// Assert
		Assert.Equal(2, findings.Length);
		Assert.All(findings, static finding => Assert.Equal(KEY, finding.Key));
		Assert.All(findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Empty(catalog.OpenProblems);
		Assert.Contains(findings, static finding => finding.Text.Contains("applies to every credential domain", StringComparison.Ordinal));
		Assert.Contains(findings, static finding => finding.Text.Contains("nothing to remove", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies what the removal does to an audit that another package recorded: it is removed, as any package may remove the audit, and the removal is recorded with this package as the actor; it is neither a problem nor information that there
	/// was nothing to remove, and it registers nothing: no service is added to the collection, because a removal that found something to remove is no reason to register the options.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_OfAnAuditThatAnotherPackageRecorded_RemovesItAndNamesThisPackageAsTheActor()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([(FeatureAction.Added, "Contoso.Other"), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies that after a removal an invalid value in the configuration section no longer fails the start of the host, and the section is no longer bound: the options are back to their default whatever the configuration holds, because the binding, the
	/// validation at start and the validator went with the audit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RemoveHashChainedAudit_AfterTheAuditWasAdded_LetsTheHostStartOnAnInvalidValueAndNoLongerBindsTheSection()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?> { [SECTION + ":MaxPendingRecords"] = "0" }))
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddHashChainedAudit(NewDestination).RemoveHashChainedAudit()))
			.Build();

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		AuditChainOptions options = host.Services.GetRequiredService<IOptions<AuditChainOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
		Assert.Equal(1024, options.MaxPendingRecords);
	}

	/// <summary>
	/// Verifies that the chain and an audit sink that NetTiller.Core records live side by side, each under its own key and owner, and that the removal of the chain takes out only the item of the chain: the sink stays in force and registered.
	/// </summary>
	[Fact]
	public void RemoveHashChainedAudit_NextToAnAuditSinkOfNetTillerCore_RemovesOnlyTheItemOfTheChain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static governance => governance.AddAuditSink(new TrivialSink()).AddHashChainedAudit(NewDestination));
		FeatureRecord[] before = [.. CatalogOf(services).Effective.Where(static record => record.Seam == "governance")];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveHashChainedAudit());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord[] after = [.. catalog.Effective.Where(static record => record.Seam == "governance")];

		// Assert
		Assert.Equal(2, before.Length);
		Assert.Contains(before, static record => record.Key == KEY && record.Owner == PACKAGE);
		FeatureRecord sink = Assert.Single(after);
		Assert.StartsWith("audit-sink.", sink.Key, StringComparison.Ordinal);
		Assert.Equal("GoldBull.NetTiller.Core", sink.Owner);
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Equal(1, CountOf<IAuditSink>(services));
		Assert.Equal(typeof(TrivialSink), Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IAuditSink)).ImplementationInstance?.GetType());
	}

	#endregion

	private sealed class TrivialSink : IAuditSink
	{
		public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	private sealed class ForeignValidator : IValidateOptions<AuditChainOptions>
	{
		public ValidateOptionsResult Validate(string? name, AuditChainOptions options) => ValidateOptionsResult.Skip;
	}
}
