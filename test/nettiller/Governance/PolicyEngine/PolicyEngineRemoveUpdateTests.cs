// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the verbs that remove the policy engine and change its options: that a removal undoes exactly what the engine added and nothing else, that an update is applied after the configuration and is recorded, what each does when the engine is
/// absent, and the owner and the scope that each records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineRemoveUpdateTests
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

	private static PolicyEngineOptions OptionsOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
	}

	private static ServiceCollection Fresh(out INetTillerBuilder nettiller)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		nettiller = services.AddNetTiller();
		return services;
	}

	private static void Governance(INetTillerBuilder nettiller, Action<IGovernanceBuilder> verbs) => _ = nettiller.ConfigureGovernance(verbs);

	/// <summary>
	/// Verifies that the verbs refuse a missing scope and a missing change.
	/// </summary>
	[Fact]
	public void RemoveAndUpdate_WithoutTheirArguments_Throw()
	{
		// Arrange
		IGovernanceBuilder? builder = null;
		_ = Fresh(out INetTillerBuilder nettiller);
		IGovernanceBuilder? scope = null;
		Governance(nettiller, governance => scope = governance);

		// Act and Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.RemovePolicyEngine()).ParamName);
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => builder!.UpdatePolicyEngine(static _ => { })).ParamName);
		Assert.Equal("configure", Assert.Throws<ArgumentNullException>(() => scope!.UpdatePolicyEngine(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that removing the engine right after adding it leaves the service collection exactly as it was before the engine was added: the same descriptors, the same objects, in the same order.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_AfterAdd_LeavesTheServicesAsTheyWereBefore()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddPolicyEngine());
		int whileAdded = services.Count;
		Governance(nettiller, static governance => governance.RemovePolicyEngine());

		// Assert
		Assert.True(whileAdded > before.Length);
		Assert.Equal(before.Length, services.Count);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that removing the engine also drops what an update configured, and that the services of other packages that sit between and after the engine's own stay, in order.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_DropsWhatUpdateConfigured_AndLeavesTheServicesOfOtherPackages()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddCommandPolicy<OtherPolicy>().AddSessionWriteGate<OtherGate>());
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.AddPolicyEngine().UpdatePolicyEngine(static options => options.MaxPatternLength = 300).AddApprovalHook<OtherHook>());
		ServiceDescriptor hook = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IApprovalHook));
		Governance(nettiller, static governance => governance.RemovePolicyEngine());

		// Assert
		Assert.True(before.Append(hook).SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Equal(typeof(OtherPolicy), Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)).ImplementationType);
		Assert.Equal(typeof(OtherGate), Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate)).ImplementationType);
	}

	/// <summary>
	/// Verifies that on a collection that holds nothing else the removal takes out the services of the engine and of its options and leaves the registrations that every package of the container shares (the open generic services of the options and the
	/// startup validator), which another package may rely on.
	/// </summary>
	[Fact]
	public void UnregisterEngine_OnABareCollection_LeavesTheRegistrationsThatEveryPackageShares()
	{
		// Arrange
		ServiceCollection services = new();
		PolicyEngineBuilderExtensions.RegisterEngine(services);
		int withTheEngine = services.Count;

		// Act
		PolicyEngineBuilderExtensions.UnregisterEngine(services);
		Type[] left = [.. services.Select(static descriptor => descriptor.ServiceType)];

		// Assert
		Assert.True(withTheEngine > left.Length);
		Assert.Contains(typeof(IOptions<>), left);
		Assert.Contains(typeof(IOptionsMonitor<>), left);
		Assert.Contains(typeof(IStartupValidator), left);
		Assert.DoesNotContain(typeof(ICommandPolicy), left);
		Assert.DoesNotContain(typeof(ISessionWriteGate), left);
		Assert.DoesNotContain(typeof(PolicyRuleSet), left);
		Assert.DoesNotContain(typeof(EngineRegistrations), left);
		Assert.DoesNotContain(typeof(IValidateOptions<PolicyEngineOptions>), left);
		Assert.DoesNotContain(typeof(IConfigureOptions<PolicyEngineOptions>), left);
		Assert.DoesNotContain(typeof(IOptionsChangeTokenSource<PolicyEngineOptions>), left);
	}

	/// <summary>
	/// Verifies that the removal is recorded on the governance seam for the whole container under the owner of the package, with no finding, and that the engine is no longer in force.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_RecordsTheRemovalWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddPolicyEngine().RemovePolicyEngine());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord removed = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Removed);

		// Assert
		Assert.Equal("governance", removed.Seam);
		Assert.Equal(FeatureScope.Container, removed.Scope);
		Assert.Equal(PACKAGE, removed.Owner);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Key == KEY);
	}

	/// <summary>
	/// Verifies that removing an engine that was never added is information that says there was nothing to remove, not a problem, that it adds no record and registers nothing.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_OfAnAbsentEngine_RecordsInformationAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];

		// Act
		Governance(nettiller, static governance => governance.RemovePolicyEngine());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Key == KEY);

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Empty(catalog.OpenProblems);
		Assert.DoesNotContain(catalog.History, static record => record.Key == KEY);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that an engine that was removed can be added again, once: the second addition registers one set of services, not two.
	/// </summary>
	[Fact]
	public void AddPolicyEngine_AfterARemoval_RegistersOneSetOfServices()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddPolicyEngine());
		int once = services.Count;
		Governance(nettiller, static governance => governance.RemovePolicyEngine());

		// Act
		Governance(nettiller, static governance => governance.AddPolicyEngine());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(once, services.Count);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(ISessionWriteGate)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IValidateOptions<PolicyEngineOptions>)));
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(IConfigureOptions<PolicyEngineOptions>)));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed, FeatureAction.Added], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies that a second cycle of addition and removal leaves the service collection exactly as it was before the engine was added, so that nothing of the first cycle stays behind to be removed or kept by the second: the same descriptors, the same objects, in the same
	/// order, and the history holds both cycles.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_AfterAnAddRemoveAddCycle_LeavesTheServicesAsTheyWereBefore()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];
		Governance(nettiller, static governance => governance.AddPolicyEngine());
		Governance(nettiller, static governance => governance.RemovePolicyEngine());
		Governance(nettiller, static governance => governance.AddPolicyEngine());

		// Act
		Governance(nettiller, static governance => governance.RemovePolicyEngine());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed, FeatureAction.Added, FeatureAction.Removed], catalog.History.Where(static record => record.Key == KEY).Select(static record => record.Action));
	}

	/// <summary>
	/// Verifies that a removal from a keyed builder is information that it applies to every credential domain, and that it removes the services of the whole container.
	/// </summary>
	[Fact]
	public void RemovePolicyEngine_FromAKeyedBuilder_SaysItAppliesToEveryDomain_AndRemovesTheServices()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.RemovePolicyEngine());

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Contains(catalog.Findings, static finding => finding.Key == KEY && finding.Severity == FeatureSeverity.Information && finding.Text.Contains("applies to every credential domain", StringComparison.Ordinal));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(0, services.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
	}

	/// <summary>
	/// Verifies that an update changes the options, is recorded as an update of the engine on the governance seam for the whole container under the owner of the package, with no finding, and that the registrations of the engine are not doubled.
	/// </summary>
	[Fact]
	public void UpdatePolicyEngine_ChangesTheOptions_AndIsRecorded()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddPolicyEngine().UpdatePolicyEngine(static options =>
		{
			options.MaxPatternLength = 300;
			options.Rules.Add(Rule(PolicyEffect.Deny, commands: ["^reload"]));
		}));

		// Act
		PolicyEngineOptions options = OptionsOf(services);
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord updated = Assert.Single(catalog.History, static record => record.Key == KEY && record.Action == FeatureAction.Updated);

		// Assert
		Assert.Equal(300, options.MaxPatternLength);
		Assert.Equal(["^reload"], Assert.Single(options.Rules).Commands);
		Assert.Equal("governance", updated.Seam);
		Assert.Equal(FeatureScope.Container, updated.Scope);
		Assert.Equal(PACKAGE, updated.Owner);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Key == KEY);
		Assert.Equal(1, services.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy)));
	}

	/// <summary>
	/// Verifies that several updates are all applied, in the order they were made, after the values of the configuration, so that a value from the code wins over the same value from the configuration and the rules of both are kept.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdatePolicyEngine_IsAppliedInOrderAfterTheConfiguration()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			[$"{SECTION}:MaxPatternLength"] = "512",
			[$"{SECTION}:MatchTimeout"] = "00:00:02",
			[$"{SECTION}:Rules:0:Effect"] = "Deny",
		};
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance
				.AddPolicyEngine()
				.UpdatePolicyEngine(static options => options.MaxPatternLength = 300)
				.UpdatePolicyEngine(static options =>
				{
					options.MaxPatternLength += 1;
					options.Rules.Add(Rule(PolicyEffect.Allow));
				})))
			.Build();

		// Act
		await host.StartAsync(Ct);
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(301, options.MaxPatternLength);
		Assert.Equal(TimeSpan.FromSeconds(2), options.MatchTimeout);
		Assert.Equal([PolicyEffect.Deny, PolicyEffect.Allow], options.Rules.Select(static rule => rule.Effect));
	}

	/// <summary>
	/// Verifies that an update that makes the options invalid fails the start of the host with the message of the validator.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UpdatePolicyEngine_WithAnInvalidValue_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine().UpdatePolicyEngine(static options => options.MaxPatternLength = 0)))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("MaxPatternLength must be from 1 to 1024.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that updating an engine that was never added is a problem of the feature log that names the package, that the change is not made, and that nothing is registered.
	/// </summary>
	[Fact]
	public void UpdatePolicyEngine_OfAnAbsentEngine_IsAProblem_AndChangesNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static _ => { });
		ServiceDescriptor[] before = [.. services];
		bool called = false;

		// Act
		Governance(nettiller, governance => governance.UpdatePolicyEngine(_ => called = true));
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.False(called);
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.DoesNotContain(catalog.History, static record => record.Key == KEY);
		Assert.True(before.SequenceEqual(services, ReferenceEqualityComparer.Instance));
	}

	/// <summary>
	/// Verifies that an update from a keyed builder is information that it applies to every credential domain, and still changes the options.
	/// </summary>
	[Fact]
	public void UpdatePolicyEngine_FromAKeyedBuilder_SaysItAppliesToEveryDomain_AndChangesTheOptions()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => governance.AddPolicyEngine());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.UpdatePolicyEngine(static options => options.MaxPatternLength = 300));

		// Act
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Contains(catalog.Findings, static finding => finding.Key == KEY && finding.Severity == FeatureSeverity.Information && finding.Text.Contains("applies to every credential domain", StringComparison.Ordinal));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(300, OptionsOf(services).MaxPatternLength);
	}

	/// <summary>
	/// Verifies that an update of an engine that the feature log holds but that has no registrations of this package (another route put the record there) still changes the options and does not fail.
	/// </summary>
	[Fact]
	public void UpdatePolicyEngine_WhenTheLogHoldsTheEngineWithoutItsRegistrations_StillChangesTheOptions()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		Governance(nettiller, static governance => _ = FeatureOperations.Add(governance, PACKAGE, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));

		// Act
		Governance(nettiller, static governance => governance.UpdatePolicyEngine(static options => options.MaxPatternLength = 300));

		// Assert
		Assert.Equal(300, OptionsOf(services).MaxPatternLength);
		Assert.Empty(CatalogOf(services).OpenProblems);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it: it is registered by type.")]
	private sealed class OtherPolicy : ICommandPolicy
	{
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it: it is registered by type.")]
	private sealed class OtherGate : ISessionWriteGate
	{
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(CommandPolicyDecision.Allow());
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it: it is registered by type.")]
	private sealed class OtherHook : IApprovalHook
	{
		public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken) => ValueTask.FromResult(ApprovalDecision.Allow());
	}
}
