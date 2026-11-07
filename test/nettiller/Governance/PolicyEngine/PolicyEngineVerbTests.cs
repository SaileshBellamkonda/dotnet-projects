// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the verb that adds the policy engine to the governance of a container: what it records in the feature log, what it registers (the options of the package, bound from their configuration section and validated at the start of
/// the host, the validator, and the engine as one command policy and one write gate), what it leaves alone (no approval hook, audit sink, connection guard or filter), and what a second call, a call from a keyed builder and a key that another package holds do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.PolicyEngine";

	private const string KEY = "policy-engine";

	private const string SECTION = "NetTiller:Governance:PolicyEngine";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	private static IHost HostWith(Dictionary<string, string?> settings, string? domain = null) =>
		Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
			.ConfigureServices((_, services) => services.AddNetTiller(serviceKey: domain).ConfigureGovernance(static governance => governance.AddPolicyEngine()))
			.Build();

	private static int CountOf<T>(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(T));

	/// <summary>
	/// Verifies that the verb refuses a missing scope.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_WithoutABuilder_Throws()
	{
		// Arrange
		IGovernanceBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder!.AddPolicyEngine());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the verb records one addition on the governance seam, for the whole container, under the full name of the assembly of the package as owner, and no finding.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_RecordsOneAdditionOnTheGovernanceSeamForTheWholeContainerWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord record = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal("governance", record.Seam);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal("GoldBull.NetTiller.Governance.PolicyEngine", record.Owner);
		Assert.Equal(typeof(PolicyEngineOptions).Assembly.GetName().Name, record.Owner);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Key == KEY);
	}

	/// <summary>
	/// Verifies that the verb registers the validator of the options and the binding of their section once each, and that of the governance services of NetTiller.Core it registers the engine as one command policy and one session write gate, in that
	/// order, and no approval hook, audit sink, connection guard or operation filter.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_RegistersTheOptionsTheirValidatorAndTheEngine_AndNoOtherGovernanceService()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		ServiceDescriptor[] added = [.. services.Where(descriptor => !before.Contains(descriptor))];
		Type[] governance = [.. added.Select(static descriptor => descriptor.ServiceType).Where(static type => string.Equals(type.Namespace, "GoldBull.NetTiller.Core.Governance", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(1, CountOf<IValidateOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IConfigureOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<PolicyEngineOptions>>(services));
		Assert.Equal([typeof(ICommandPolicy), typeof(ISessionWriteGate)], governance);
		Assert.Equal(typeof(PolicyEngineCommandPolicy), Assert.Single(added, static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)).ImplementationType);
		Assert.Equal(typeof(PolicyEngineWriteGate), Assert.Single(added, static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate)).ImplementationType);
		Assert.All(added.Where(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy) || descriptor.ServiceType == typeof(ISessionWriteGate)), static descriptor => Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime));
	}

	/// <summary>
	/// Verifies that a validator of the options that another package registered before the verb is left where it is and that the verb adds its own validator beside it: one binding, one change token source and two validators, the foreign one first.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_AfterAForeignValidatorOfTheOptions_AddsItsOwnValidatorBesideIt()
	{
		// Arrange
		ServiceCollection services = new();
		ForeignValidator foreign = new();
		_ = services.AddSingleton<IValidateOptions<PolicyEngineOptions>>(foreign);
		INetTillerBuilder nettiller = services.AddNetTiller();

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		ServiceDescriptor[] validators = [.. services.Where(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<PolicyEngineOptions>))];

		// Assert
		Assert.Equal(1, CountOf<IConfigureOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<PolicyEngineOptions>>(services));
		Assert.Equal(2, validators.Length);
		Assert.Same(foreign, validators[0].ImplementationInstance);
		Assert.Equal(typeof(PolicyEngineOptionsValidator), validators[1].ImplementationType);
	}

	/// <summary>
	/// Verifies that a second call from the same builder changes nothing: one record, one validator, one binding, one policy and one gate.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_CalledTwice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		ServiceDescriptor[] afterTheFirst = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Key == KEY);
		Assert.Equal(afterTheFirst, services);
		Assert.Equal(1, CountOf<IValidateOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IConfigureOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<ICommandPolicy>(services));
		Assert.Equal(1, CountOf<ISessionWriteGate>(services));
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the engine applies to every credential domain, not a problem, and that the options are the ones without a name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndBindsTheOptionsWithoutAName()
	{
		// Arrange
		Dictionary<string, string?> settings = new() { [SECTION + ":MaxPatternLength"] = "512" };
		using IHost host = HostWith(settings, domain: "lab");

		// Act
		await host.StartAsync(Ct);
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Key == KEY);
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Equal(512, host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value.MaxPatternLength);
	}

	/// <summary>
	/// Verifies that the options are bound from the section below the governance section of NetTiller, option by option.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_BindsTheSectionBelowNetTillerGovernance()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			["NetTiller:Governance:PolicyEngine:MaxPatternLength"] = "512",
			["NetTiller:Governance:PolicyEngine:MatchTimeout"] = "00:00:02",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(512, options.MaxPatternLength);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
	}

	/// <summary>
	/// Verifies that the same option names in the neighbouring sections (the section of NetTiller itself, the governance section itself and the section of another governance package) are not read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_DoesNotReadTheNeighbouringSections()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			["NetTiller:MaxPatternLength"] = "11",
			["NetTiller:PolicyEngine:MaxPatternLength"] = "12",
			["NetTiller:Governance:MaxPatternLength"] = "13",
			["NetTiller:Governance:DenyLists:MaxPatternLength"] = "14",
			["PolicyEngine:MaxPatternLength"] = "15",
			["NetTiller:Governance:PolicyEngine2:MaxPatternLength"] = "16",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(256, options.MaxPatternLength);
	}

	/// <summary>
	/// Verifies that a host with nothing configured starts with the defaults of the options.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_WithNothingConfigured_StartsTheHostWithTheDefaults()
	{
		// Arrange
		using IHost host = HostWith([]);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
		Assert.Equal(256, options.MaxPatternLength);
		Assert.Equal(TimeSpan.FromMilliseconds(100), options.MatchTimeout);
	}

	/// <summary>
	/// Verifies that an invalid value in the configuration fails the start of the host, with the message of the validator and nothing else.
	/// </summary>
	/// <param name="option">The name of the option in the section.</param>
	/// <param name="value">The configured text.</param>
	/// <param name="expected">The one message that the failure carries.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("MaxPatternLength", "0", "MaxPatternLength must be from 1 to 1024.")]
	[InlineData("MaxPatternLength", "1025", "MaxPatternLength must be from 1 to 1024.")]
	[InlineData("MatchTimeout", "00:00:00", "MatchTimeout must be greater than zero and at most five seconds.")]
	[InlineData("MatchTimeout", "00:00:06", "MatchTimeout must be greater than zero and at most five seconds.")]
	public async Task AddPolicyEngine_WithAnInvalidConfiguredValue_FailsTheStartOfTheHost(string option, string value, string expected)
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?> { [$"{SECTION}:{option}"] = value });

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(expected, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the engine, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_WhenAnotherPackageHoldsTheKey_RecordsAProblemAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = builder.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		HashSet<ServiceDescriptor> before = [.. services];
		_ = builder.ConfigureGovernance(static governance => governance.AddPolicyEngine());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("Contoso.Other", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
		Assert.Equal(0, CountOf<IValidateOptions<PolicyEngineOptions>>(services));
		Assert.Equal(0, CountOf<ICommandPolicy>(services));
		Assert.DoesNotContain(services, descriptor => !before.Contains(descriptor));
	}

	/// <summary>
	/// Verifies that adding the engine again after the feature log dropped it registers the options, their binding and their validator once, not twice: the registrations are one set however often the engine is added.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_AfterTheRecordWasRemoved_RegistersTheOptionsOnlyOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		_ = nettiller.ConfigureGovernance(static governance => _ = FeatureOperations.Remove(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddPolicyEngine());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(2, catalog.History.Count(static record => record.Key == KEY && record.Action == FeatureAction.Added));
		Assert.Equal(1, CountOf<IValidateOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IConfigureOptions<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<PolicyEngineOptions>>(services));
		Assert.Equal(1, CountOf<ICommandPolicy>(services));
		Assert.Equal(1, CountOf<ISessionWriteGate>(services));
	}

	// A validator of the options of the engine that belongs to another package: it accepts every value.
	private sealed class ForeignValidator : IValidateOptions<PolicyEngineOptions>
	{
		public ValidateOptionsResult Validate(string? name, PolicyEngineOptions options) => ValidateOptionsResult.Success;
	}
}
