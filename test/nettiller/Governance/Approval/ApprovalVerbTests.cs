// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// Tests of the verbs that add a callback approval to the governance of a container and remove it: what they record in the feature log, what they register (one approval hook and nothing else, no options and no configuration), that a removal undoes exactly that and leaves
/// every registration of other packages in place, and what a second call, a call from a keyed builder, a removal and a key that another package holds do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.Approval";

	private const string KEY = "callback-approval";

	private const string ANOTHER_CALLBACK_TEXT = "A callback approval is already in force with another callback: the callback of this call is not used and the first one stays in force. Remove the approval first to replace its callback.";

	private static readonly ApprovalCallback _callback = static (_, _) => ValueTask.FromResult<ApprovalDecision?>(null);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	// The container of NetTiller with its governance scope opened once, so that what the scope itself registers is not part of what a test compares.
	private static ServiceCollection Fresh(out INetTillerBuilder nettiller)
	{
		ServiceCollection services = new();
		nettiller = services.AddNetTiller();
		_ = nettiller.ConfigureGovernance(static _ => { });
		return services;
	}

	private static int RecordsOf(IServiceCollection services) => CatalogOf(services).History.Count;

	private static (FeatureAction Action, string Owner)[] HistoryOf(FeatureCatalog catalog) => [.. catalog.History.Where(static record => record.Key == KEY).Select(static record => (record.Action, record.Owner))];

	private static ServiceDescriptor[] HooksOf(IServiceCollection services) => [.. services.Where(static descriptor => descriptor.ServiceType == typeof(IApprovalHook))];

	private static DeviceOperationContext Context() => new(DeviceOperationKind.SendCommand, ApprovalRig.HOST, 22, "linux", $"{ApprovalRig.HOST}:22");

	#region AddCallbackApproval

	/// <summary>
	/// Verifies that the verb returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_ReturnsTheScopeItWasCalledOn()
	{
		// Arrange
		ServiceCollection services = new();
		IGovernanceBuilder? scope = null;
		IGovernanceBuilder? returned = null;

		// Act
		_ = services.AddNetTiller().ConfigureGovernance(governance =>
		{
			scope = governance;
			returned = governance.AddCallbackApproval(_callback);
		});

		// Assert
		Assert.NotNull(scope);
		Assert.Same(scope, returned);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing scope, and refuses a missing callback without recording anything or registering anything.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_WithoutItsArguments_Throws_AndChangesNothing()
	{
		// Arrange
		IGovernanceBuilder? builder = null;
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		IGovernanceBuilder? scope = null;
		_ = nettiller.ConfigureGovernance(governance => scope = governance);
		ServiceDescriptor[] before = [.. services];
		int records = RecordsOf(services);

		// Act
		ArgumentNullException withoutBuilder = Assert.Throws<ArgumentNullException>(() => builder!.AddCallbackApproval(_callback));
		ArgumentNullException withoutCallback = Assert.Throws<ArgumentNullException>(() => scope!.AddCallbackApproval(null!));

		// Assert
		Assert.Equal("builder", withoutBuilder.ParamName);
		Assert.Equal("callback", withoutCallback.ParamName);
		Assert.Equal(before, services);
		Assert.Equal(records, RecordsOf(services));
	}

	/// <summary>
	/// Verifies that the verb records one addition on the governance seam, for the whole container, under the full name of the assembly of the package as owner, and no finding and no problem at all.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_RecordsOneAdditionOnTheGovernanceSeamForTheWholeContainerWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureRecord record = Assert.Single(catalog.History, static record => record.Key == KEY);

		// Assert
		Assert.Equal("governance", record.Seam);
		Assert.Equal(FeatureAction.Added, record.Action);
		Assert.Equal(FeatureScope.Container, record.Scope);
		Assert.Equal("GoldBull.NetTiller.Governance.Approval", record.Owner);
		Assert.Equal(typeof(ApprovalBuilderExtensions).Assembly.GetName().Name, record.Owner);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that the verb writes exactly one record to the feature log: it registers its hook directly, not through the verb of NetTiller.Core that adds a hook, which would write a record of its own under the owner of the core.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_WritesNoRecordButItsOwn()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		int before = RecordsOf(services);

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));

		// Assert
		Assert.Equal(before + 1, RecordsOf(services));
	}

	/// <summary>
	/// Verifies that the verb registers one approval hook, a singleton instance of the hook of this package, and nothing else: no options, no binding, no validator and no other service.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_RegistersOneApprovalHookAndNothingElse()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));
		ServiceDescriptor added = Assert.Single(services, descriptor => !before.Contains(descriptor));

		// Assert
		Assert.Equal(before.Count + 1, services.Count);
		Assert.Equal(typeof(IApprovalHook), added.ServiceType);
		Assert.Equal(ServiceLifetime.Singleton, added.Lifetime);
		Assert.False(added.IsKeyedService);
		Assert.IsType<CallbackApprovalHook>(added.ImplementationInstance);
	}

	/// <summary>
	/// Verifies that the verb needs no configuration: a container with no <c>IConfiguration</c> builds, with its services validated, and resolves the hook.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_NeedsNoConfiguration()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Assert
		Assert.IsType<CallbackApprovalHook>(Assert.Single(provider.GetServices<IApprovalHook>()));
	}

	/// <summary>
	/// Verifies that the hook that is registered asks the callback that was added, by asking it through the hook.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_RegistersAHookOverTheCallbackThatWasAdded()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Allow());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddCallbackApproval(probe.Callback));
		using ServiceProvider provider = services.BuildServiceProvider();
		IApprovalHook hook = Assert.Single(provider.GetServices<IApprovalHook>());

		// Act
		_ = await hook.RequestAsync(Context(), Ct);

		// Assert
		Assert.Single(probe.Contexts);
	}

	/// <summary>
	/// Verifies that a second call with the same callback changes nothing and says nothing: one record, no finding and no problem at all, one hook, and the hook still asks the callback. The two delegates are two different objects (a method group is converted anew each time it
	/// is read) that are equal, so the comparison is by delegate equality and not by reference.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_CalledTwiceWithTheSameCallback_ChangesNothingTheSecondTime()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Allow());
		ApprovalCallback first = probe.Callback;
		ApprovalCallback second = probe.Callback;
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddCallbackApproval(first).AddCallbackApproval(second));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		_ = await Assert.Single(provider.GetServices<IApprovalHook>()).RequestAsync(Context(), Ct);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first, second);
		Assert.Single(catalog.History, static record => record.Key == KEY);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Single(HooksOf(services));
		Assert.Single(probe.Contexts);
	}

	/// <summary>
	/// Verifies that a second call with another callback is a problem of the feature log, which fails the start of a host, and that it changes nothing else: the fixed text names no callback and no value, the first callback stays in force and is the one that the hook asks, there is
	/// one record and one hook, and nothing else is recorded.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_CalledTwiceWithAnotherCallback_RecordsAProblem_AndTheFirstCallbackStaysInForce()
	{
		// Arrange
		CallbackProbe first = CallbackProbe.Answering(ApprovalDecision.Allow());
		CallbackProbe second = CallbackProbe.Answering(ApprovalDecision.Allow());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddCallbackApproval(first.Callback).AddCallbackApproval(second.Callback));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		_ = await Assert.Single(provider.GetServices<IApprovalHook>()).RequestAsync(Context(), Ct);
		FeatureFinding problem = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(problem, Assert.Single(catalog.OpenProblems));
		Assert.Equal(new FeatureFinding("governance", KEY, null, FeatureSeverity.Problem, ANOTHER_CALLBACK_TEXT, PACKAGE), problem);
		Assert.Equal([(FeatureAction.Added, PACKAGE)], HistoryOf(catalog));
		Assert.Single(HooksOf(services));
		Assert.Single(first.Contexts);
		Assert.Empty(second.Contexts);
	}

	/// <summary>
	/// Verifies that the problem of a second call with another callback fails the start of a host with the message of the feature log, which holds the fixed text, so a host that believed its second callback was in force does not run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_CalledTwiceWithAnotherCallback_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCallbackApproval(CallbackProbe.Answering(ApprovalDecision.Allow()).Callback).AddCallbackApproval(CallbackProbe.Answering(ApprovalDecision.Deny()).Callback)))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal($"NetTiller feature problem on the seam 'governance' (key 'callback-approval'): {ANOTHER_CALLBACK_TEXT}", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a second call with another callback from the builder of another credential domain is the same problem, recorded for that domain, and that the first callback stays in force; the information that the approval applies to every domain is not recorded for the second
	/// call (the call records nothing but the problem).
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_WithAnotherCallbackFromAKeyedBuilder_RecordsTheProblemForThatDomain()
	{
		// Arrange
		CallbackProbe first = CallbackProbe.Answering(ApprovalDecision.Allow());
		CallbackProbe second = CallbackProbe.Answering(ApprovalDecision.Allow());
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(governance => governance.AddCallbackApproval(first.Callback));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(governance => governance.AddCallbackApproval(second.Callback));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		_ = await Assert.Single(provider.GetServices<IApprovalHook>()).RequestAsync(Context(), Ct);
		FeatureFinding problem = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(problem, Assert.Single(catalog.OpenProblems));
		Assert.Equal(new FeatureFinding("governance", KEY, "lab", FeatureSeverity.Problem, ANOTHER_CALLBACK_TEXT, PACKAGE), problem);
		Assert.Single(first.Contexts);
		Assert.Empty(second.Contexts);
	}

	/// <summary>
	/// Verifies that a call from a keyed builder is information that the approval applies to every credential domain, not a problem, and that the hook is registered for the whole container.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_FromAKeyedBuilder_SaysItAppliesToEveryDomainAndRegistersTheHook()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding finding = Assert.Single(catalog.Findings);

		// Assert
		Assert.Equal(KEY, finding.Key);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Empty(catalog.OpenProblems);
		Assert.Single(HooksOf(services));
	}

	/// <summary>
	/// Verifies that when another package already holds the key of the approval, the call is a problem of the feature log that names this package, and it adds no service at all.
	/// </summary>
	[Fact]
	public void AddCallbackApproval_WhenAnotherPackageHoldsTheKey_RecordsAProblemAndAddsNoService()
	{
		// Arrange
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, "Contoso.Other"));
		ServiceDescriptor[] before = [.. services];
		_ = nettiller.ConfigureGovernance(static governance => governance.AddCallbackApproval(_callback));

		// Act
		FeatureCatalog catalog = CatalogOf(services);
		FeatureFinding problem = Assert.Single(catalog.OpenProblems);

		// Assert
		Assert.Equal(KEY, problem.Key);
		Assert.Equal(PACKAGE, problem.Owner);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("Contoso.Other", Assert.Single(catalog.History, static record => record.Key == KEY).Owner);
		Assert.Equal(before, services);
	}

	/// <summary>
	/// Verifies that adding the approval again after a removal registers one hook, not two, and that the hook asks the callback of the new call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_AfterARemoval_RegistersOneHookOverTheNewCallback()
	{
		// Arrange
		CallbackProbe old = CallbackProbe.Answering(ApprovalDecision.Allow());
		CallbackProbe current = CallbackProbe.Answering(ApprovalDecision.Allow());
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(governance => governance.AddCallbackApproval(old.Callback));
		_ = nettiller.ConfigureGovernance(static governance => governance.RemoveCallbackApproval());

		// Act
		_ = nettiller.ConfigureGovernance(governance => governance.AddCallbackApproval(current.Callback));
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = await Assert.Single(provider.GetServices<IApprovalHook>()).RequestAsync(Context(), Ct);

		// Assert
		Assert.Equal([(FeatureAction.Added, PACKAGE), (FeatureAction.Removed, PACKAGE), (FeatureAction.Added, PACKAGE)], HistoryOf(provider.GetRequiredService<FeatureCatalog>()));
		Assert.Empty(old.Contexts);
		Assert.Single(current.Contexts);
	}

	/// <summary>
	/// Verifies that when the feature log was changed without the verb (another package recorded the removal of the approval) and the approval is added again, the hook of the earlier call does not stay behind: one hook is registered, and it asks the new callback.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCallbackApproval_WhenTheLogSaysItWasRemoved_ReplacesTheHookThatStayedBehind()
	{
		// Arrange
		CallbackProbe old = CallbackProbe.Answering(ApprovalDecision.Allow());
		CallbackProbe current = CallbackProbe.Answering(ApprovalDecision.Allow());
		ServiceCollection services = Fresh(out INetTillerBuilder nettiller);
		_ = nettiller.ConfigureGovernance(governance => governance.AddCallbackApproval(old.Callback));
		_ = nettiller.ConfigureGovernance(static governance => governance.RecordFeature(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Removed, FeatureScope.Container, "Contoso.Other"));

		// Act
		_ = nettiller.ConfigureGovernance(governance => governance.AddCallbackApproval(current.Callback));
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = await Assert.Single(provider.GetServices<IApprovalHook>()).RequestAsync(Context(), Ct);

		// Assert
		Assert.Empty(old.Contexts);
		Assert.Single(current.Contexts);
	}

	#endregion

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
