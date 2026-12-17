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
public sealed partial class AuditChainVerbTests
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
