// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.AuditChain;

public sealed partial class AuditChainVerbTests
{
	#region AddHashChainedAudit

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
}
