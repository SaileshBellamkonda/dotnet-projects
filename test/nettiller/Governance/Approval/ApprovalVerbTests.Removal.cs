// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.Approval;

public sealed partial class ApprovalVerbTests
{
	#region RemoveCallbackApproval

	/// <summary>
	/// Verifies that the removal returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IGovernanceBuilder? scope = null;
		IGovernanceBuilder? returned = null;

		// Act
		_ = services.AddNetTiller().ConfigureGovernance(governance =>
		{
			scope = governance;
			returned = governance.RemoveCallbackApproval();
		});

		// Assert
		Assert.NotNull(scope);
		Assert.Same(scope, returned);
	}

	/// <summary>
	/// Verifies that the removal refuses a missing scope.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_WithoutABuilder_Throws()
	{
		// Arrange
		IGovernanceBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder!.RemoveCallbackApproval());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that removing the approval right after adding it takes the record out of force with this package as the actor, with no finding and no problem at all, and leaves the service collection exactly as it was before the approval was added: the same descriptors, the same
	/// objects, in the same order.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_AfterTheApprovalWasAdded_RecordsTheRemovalAndLeavesTheServicesAsTheyWere()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));
		int whileAdded = services.Count;

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal(before.Length + 1, whileAdded);
		Assert.Equal(before, services);
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the removal takes out the hook of this package and no other registration: the hooks of other packages, the one added before with the verb of NetTiller.Core, the ones registered after by hand and one registered under a service key, stay in the collection, the same descriptors in the same order.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_TakesOutItsOwnHookOnly_AndLeavesTheHooksOfOtherPackagesInOrder()
	{
		// Arrange
		FixedHook earlier = new(ApprovalDecision.Allow());
		FixedHook later = new(ApprovalDecision.Allow());
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(governance => governance.AddApprovalHook(earlier).AddCallbackApproval(_callback));
		_ = services.AddSingleton<IApprovalHook>(later);
		_ = services.AddSingleton<IApprovalHook>(new FixedHook(ApprovalDecision.Deny("ticket.missing")));
		_ = services.AddKeyedSingleton<IApprovalHook>("contoso", new FixedHook(ApprovalDecision.Deny("ticket.missing")));
		ServiceDescriptor[] withOurs = [.. services];
		ServiceDescriptor ours = Assert.Single(withOurs, static descriptor => descriptor.ServiceType == typeof(IApprovalHook) && descriptor.ImplementationInstance is CallbackApprovalHook);

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());

		// Assert
		Assert.Equal([.. withOurs.Where(descriptor => !ReferenceEquals(descriptor, ours))], services);
		Assert.Equal(4, HooksOf(services).Length);
	}

	/// <summary>
	/// Verifies that the removal takes the hook out even when the log does not hold the approval any more (another package recorded its removal): the removal is information that there was nothing to remove, and the hook is gone all the same.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_WhenTheLogSaysItWasRemoved_StillTakesTheHookOut()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Removed, FeatureScope.Container, "Contoso.Other"));

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(before, services);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Contains("nothing to remove", finding.Text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that after an addition, a removal, an addition and a removal the service collection is as it was before the first addition.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_AfterAnAddRemoveAddCycle_LeavesTheServicesAsTheyWere()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback).RemoveCallbackApproval().AddCallbackApproval(_callback).RemoveCallbackApproval());

		// Assert
		Assert.Equal(before, services);
	}

	/// <summary>
	/// Verifies that the removal when no approval is in force records the information that there was nothing to remove, never a problem, adds no record to the history and registers nothing.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_WhenNoApprovalIsInForce_RecordsInformationAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());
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
		Assert.Equal(before, services);
	}

	/// <summary>
	/// Verifies that a second removal in a row records the information that there was nothing to remove, because the first one took the approval out of force.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_Twice_FindsNothingToRemoveTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback).RemoveCallbackApproval().RemoveCallbackApproval());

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
	public void RemoveCallbackApproval_FromAKeyedBuilder_SaysItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.RemoveCallbackApproval());

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding[] findings = [.. catalog.Findings];

		// Assert
		Assert.All(findings, static finding => Assert.Equal(KEY, finding.Key));
		Assert.All(findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(2, findings.Length);
		Assert.Contains(findings, static finding => finding.Text.Contains("applies to every credential domain", StringComparison.Ordinal));
		Assert.Contains(findings, static finding => finding.Text.Contains("nothing to remove", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies what the removal does to an approval that another package recorded: it is removed, as any package may remove the approval, and the removal is recorded with this package as the actor; it is neither a problem nor information that there was nothing to remove, and
	/// it registers nothing, because there was no hook of this package to take out.
	/// </summary>
	[Fact]
	public void RemoveCallbackApproval_OfAnApprovalThatAnotherPackageRecorded_RemovesItAndNamesThisPackageAsTheActor()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());
		FeatureCatalog catalog = CatalogOf(services);

		// Assert
		Assert.Equal([(FeatureAction.Added, "Contoso.Other"), (FeatureAction.Removed, PACKAGE)], HistoryOf(catalog));
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal(before, services);
	}

	/// <summary>
	/// Verifies, on a bare collection, that taking the hooks out reaches the first and the last registration of the collection, takes out every hook of this package and leaves everything else, whether it is an approval hook of another package, a registration under a service key or a service of another type.
	/// </summary>
	[Fact]
	public void UnregisterHook_OnABareCollection_TakesOutEveryHookOfThePackage_AndNothingElse()
	{
		// Arrange
		FixedHook foreign = new(ApprovalDecision.Allow());
		ServiceCollection services = new();
		_ = services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(_callback));
		_ = services.AddSingleton<IApprovalHook>(foreign);
		_ = services.AddKeyedSingleton<IApprovalHook>("contoso", foreign);
		_ = services.AddSingleton<ICommandPolicy>(new AskingPolicy("uname -a", "change.window"));
		_ = services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(_callback));
		ServiceDescriptor[] foreignOnly = [services[1], services[2], services[3]];

		// Act
		ApprovalBuilderExtensions.UnregisterHook(services);

		// Assert
		Assert.Equal(foreignOnly, services);
	}

	/// <summary>
	/// Verifies, on a bare collection, that hooks of this package that lie next to each other are all taken out: the removal does not skip the registration that follows one it removed.
	/// </summary>
	[Fact]
	public void UnregisterHook_OnABareCollection_TakesOutHooksOfThePackageThatLieNextToEachOther()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IApprovalHook>(new FixedHook(ApprovalDecision.Allow()));
		_ = services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(_callback));
		_ = services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(_callback));
		_ = services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(_callback));
		ServiceDescriptor foreign = services[0];

		// Act
		ApprovalBuilderExtensions.UnregisterHook(services);

		// Assert
		Assert.Equal([foreign], services);
	}

	#endregion
}
