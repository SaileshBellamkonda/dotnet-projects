// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The verbs of the guard (<c>AddConnectionGuard</c> and <c>RemoveConnectionGuard</c>) and the feature-verb contract run against them.</content>
public sealed partial class ConnectionGuardTests
{
	private const string EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	private static string KeyOf(string typeName) => "connection-guard." + typeName;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	/// <summary>
	/// Verifies that the verb records an addition on the governance seam with the container scope, under the owner of the core, with the key of the kind and the type, and writes no finding; as a type and as an instance.
	/// </summary>
	/// <param name="asInstance">Whether the guard is added as an instance.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddConnectionGuard_OnTheDefaultBuilder_RecordsTheContainerScope(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance => _ = asInstance ? governance.AddConnectionGuard(new VerbGuardOne()) : governance.AddConnectionGuard<VerbGuardOne>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureRecord record = Assert.Single(catalog.History);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, KeyOf(nameof(VerbGuardOne)), FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE), record);
		Assert.Empty(catalog.Findings);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard));
	}

	/// <summary>
	/// Verifies that adding the same type again, with either overload, registers nothing and records nothing again.
	/// </summary>
	[Fact]
	public void AddConnectionGuard_ForTheSameTypeTwice_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddConnectionGuard<VerbGuardOne>().AddConnectionGuard<VerbGuardOne>().AddConnectionGuard(new VerbGuardOne()));
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard));
		Assert.Single(catalog.History);
	}

	/// <summary>
	/// Verifies that adding a type that a host has registered itself records the addition but registers it no second time.
	/// </summary>
	[Fact]
	public void AddConnectionGuard_ForATypeTheHostRegistered_RegistersItNoSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IConnectionGuard, VerbGuardOne>();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddConnectionGuard<VerbGuardOne>());

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IConnectionGuard));
	}

	/// <summary>
	/// Verifies that the verb called from the builder of a credential domain registers for the whole container and is information that it applies to every domain, never a problem.
	/// </summary>
	[Fact]
	public void AddConnectionGuard_OnAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddConnectionGuard<VerbGuardOne>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KeyOf(nameof(VerbGuardOne)), "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, FeatureOwners.CORE), finding);
		Assert.Equal(FeatureScope.Container, Assert.Single(catalog.Effective).Scope);
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(VerbGuardOne)), null));
	}

	/// <summary>
	/// Verifies that removing a guard removes every registration of its type, whoever made it and as a type or as an instance, records the removal, and leaves the other guards in their order.
	/// </summary>
	/// <param name="asInstance">Whether the guard is removed by an instance of its type.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemoveConnectionGuard_OfARegisteredGuard_RemovesItAndKeepsTheOthers(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(static governance => governance.AddConnectionGuard<VerbGuardOne>().AddConnectionGuard<VerbGuardTwo>().AddConnectionGuard<VerbGuardThree>());
		_ = services.AddSingleton<IConnectionGuard>(new VerbGuardOne());

		// Act
		_ = builder.ConfigureGovernance(governance => _ = asInstance ? governance.RemoveConnectionGuard(new VerbGuardOne()) : governance.RemoveConnectionGuard<VerbGuardOne>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([typeof(VerbGuardTwo), typeof(VerbGuardThree)], services.Where(static descriptor => descriptor.ServiceType == typeof(IConnectionGuard)).Select(static descriptor => descriptor.ImplementationType));
		Assert.False(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(VerbGuardOne)), null));
		Assert.True(catalog.Has(FeatureSeams.GOVERNANCE, KeyOf(nameof(VerbGuardTwo)), null));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that removing a guard that is not there is information and not a problem, with either overload.
	/// </summary>
	/// <param name="asInstance">Whether the guard is removed by an instance of its type.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemoveConnectionGuard_OfAnAbsentGuard_IsInformationNotAProblem(bool asInstance)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureGovernance(governance => _ = asInstance ? governance.RemoveConnectionGuard(new VerbGuardOne()) : governance.RemoveConnectionGuard<VerbGuardOne>());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		FeatureFinding finding = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(KeyOf(nameof(VerbGuardOne)), finding.Key);
		Assert.Empty(catalog.Effective);
	}

	/// <summary>
	/// Verifies the argument checks of the four verbs.
	/// </summary>
	[Fact]
	public void TheVerbs_RejectNullArguments()
	{
		// Arrange
		IGovernanceBuilder? captured = null;
		_ = new ServiceCollection().AddNetTillerWithoutDefaultRecords().ConfigureGovernance(builder => captured = builder);

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddConnectionGuard<VerbGuardOne>(null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddConnectionGuard(null!, new VerbGuardOne()));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.AddConnectionGuard(captured!, null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveConnectionGuard<VerbGuardOne>(null!));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveConnectionGuard(null!, new VerbGuardOne()));
		Assert.Throws<ArgumentNullException>(() => GovernanceBuilderExtensions.RemoveConnectionGuard(captured!, null!));
	}

	#region The feature-verb contract

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that adding the same guard twice changes nothing the second time.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ConnectionGuardVerbs_AddingTheSameGuardTwice_ChangesNothingTheSecondTime() => RunScenarioAsync("Add_TheSameItemTwice_ChangesNothingTheSecondTime");

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that removing a guard that is not there is information, not a problem.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ConnectionGuardVerbs_RemovingAnAbsentGuard_RecordsInformationNotAProblem() => RunScenarioAsync("Remove_OfAnAbsentItem_RecordsInformationNotAProblem");

	/// <summary>
	/// Verifies, with the contract scenarios of the feature verbs, that the verbs called from a keyed builder are information that they apply to every domain.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task ConnectionGuardVerbs_FromAKeyedBuilder_RecordInformation() => RunScenarioAsync("ContainerVerb_FromAKeyedBuilder_RecordsInformation");

	private static Task RunScenarioAsync(string scenario) => FeatureVerbContractScenarios.Find(scenario).RunAsync(new GuardVerbHarness(), Ct);

	private sealed class GuardVerbHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.GOVERNANCE,
				Scope = FeatureScope.Container,
				Keys = [KeyOf(nameof(VerbGuardOne)), KeyOf(nameof(VerbGuardTwo))],
				Add = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = key.EndsWith(nameof(VerbGuardOne), StringComparison.Ordinal) ? governance.AddConnectionGuard<VerbGuardOne>() : governance.AddConnectionGuard<VerbGuardTwo>()),
				Remove = static (builder, key) => _ = builder.ConfigureGovernance(governance => _ = key.EndsWith(nameof(VerbGuardOne), StringComparison.Ordinal) ? governance.RemoveConnectionGuard<VerbGuardOne>() : governance.RemoveConnectionGuard<VerbGuardTwo>()),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTillerWithoutDefaultRecords(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services) => CatalogOf(services);
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class VerbGuardOne : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class VerbGuardTwo : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class VerbGuardThree : IConnectionGuard
	{
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}
}
