// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class AuditChainVerbTests
{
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
}
