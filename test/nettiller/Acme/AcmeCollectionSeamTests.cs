// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of what the feature log does with the items that a package outside NetTiller adds to, removes from and updates in a collection of the container (the governance seam), through the public <see cref="FeatureOperations.Add"/>,
/// <see cref="FeatureOperations.Remove"/> and <see cref="FeatureOperations.Update"/>: an item that another owner added is a reported problem and stays with the first owner, the removal of an item that is not there is information,
/// and the update of an item that is not there is a problem.
/// </summary>
public sealed class AcmeCollectionSeamTests
{
	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of these tests.
	private const string ADDED_BY_ANOTHER_OWNER_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private const string NOTHING_TO_REMOVE_TEXT = "There was nothing to remove.";

	private const string NOTHING_TO_UPDATE_TEXT = "There was nothing to update, so this call changed nothing.";

	private const string APPLIES_TO_EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	// The key that the Acme verbs record the policy under: the kind, a dot and the name of the type.
	private const string POLICY_KEY = "acme-policy.AcmePolicy";

	private static int PolicyRegistrations(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(ICommandPolicy));

	private static void AddAsContoso(IGovernanceBuilder governance) =>
		Assert.True(FeatureOperations.Add(governance, AcmeProbe.CONTOSO, FeatureSeams.GOVERNANCE, AcmeVerbs.PolicyKey(), FeatureScope.Container));

	/// <summary>
	/// Verifies that the first addition of the item registers it once and records it as added under the owner of the package, with no finding.
	/// </summary>
	[Fact]
	public void AddAcmePolicy_AsTheFirstAddition_RecordsItAsAdded_AndRegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<FeatureRecord> history = AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE);

		// Assert
		Assert.Equal([new FeatureRecord(FeatureSeams.GOVERNANCE, POLICY_KEY, FeatureAction.Added, FeatureScope.Container, null, AcmeVerbs.OWNER)], history);
		Assert.Empty(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
		Assert.Equal(1, PolicyRegistrations(services));
	}

	/// <summary>
	/// Verifies that adding what the same owner added changes nothing: no second record, no second registration and no finding.
	/// </summary>
	[Fact]
	public void AddAcmePolicy_Twice_ChangesNothingTheSecondTime()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAcmePolicy().AddAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureRecord only = Assert.Single(AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE));

		// Assert
		Assert.Equal(FeatureAction.Added, only.Action);
		Assert.Empty(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
		Assert.Equal(1, PolicyRegistrations(services));
	}

	/// <summary>
	/// Verifies that adding an item that another owner added is a problem with fixed text that carries the key and the owner of the second call, that the item stays with the first owner and is not registered a second time, and that the
	/// problem fails the validation of the options of NetTiller.
	/// </summary>
	[Fact]
	public void AddAcmePolicy_AfterAnotherOwnerAddedTheItem_ReportsAProblem_AndTheItemStaysWithTheFirstOwner()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance =>
		{
			AddAsContoso(governance);
			_ = governance.AddAcmePolicy();
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
		FeatureRecord inForce = Assert.Single(AcmeProbe.EffectiveOf(provider, FeatureSeams.GOVERNANCE));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, POLICY_KEY, null, FeatureSeverity.Problem, ADDED_BY_ANOTHER_OWNER_TEXT, AcmeVerbs.OWNER), problem);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, POLICY_KEY, FeatureAction.Added, FeatureScope.Container, null, AcmeProbe.CONTOSO), inForce);
		_ = Assert.Single(AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE));
		Assert.Equal(0, PolicyRegistrations(services));
		Assert.Equal(["NetTiller feature problem on the seam 'governance' (key 'acme-policy.AcmePolicy'): " + ADDED_BY_ANOTHER_OWNER_TEXT], failure.Failures);
	}

	/// <summary>
	/// Verifies that the operation tells the verb whether it added the item: true for the first addition, false when the item was there, from the same owner or from another.
	/// </summary>
	[Fact]
	public void Add_ReturnsWhetherTheItemWasAdded()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeProbe.PlainBuilder builder = new(services);

		// Act
		bool first = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "shared", FeatureScope.Container);
		bool sameOwner = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "shared", FeatureScope.Container);
		bool otherOwner = FeatureOperations.Add(builder, AcmeProbe.CONTOSO, FeatureSeams.GOVERNANCE, "shared", FeatureScope.Container);

		// Assert
		Assert.True(first);
		Assert.False(sameOwner);
		Assert.False(otherOwner);
		Assert.Equal(AcmeVerbs.OWNER, Assert.Single(AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE)).Owner);
	}

	/// <summary>
	/// Verifies that the removal of an item that is not there is information with fixed text, that nothing is recorded as removed, and that the options still validate.
	/// </summary>
	[Fact]
	public void RemoveAcmePolicy_OfAnItemThatIsNotThere_IsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.RemoveAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding information = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, POLICY_KEY, null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, AcmeVerbs.OWNER), information);
		Assert.Empty(AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the removal of an item that is in force removes it, whoever added it, because the owner of a removal is the actor and never a filter, and that it writes no finding.
	/// </summary>
	[Fact]
	public void RemoveAcmePolicy_OfAnItemAnotherOwnerAdded_RemovesItWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance =>
		{
			AddAsContoso(governance);
			_ = governance.RemoveAcmePolicy();
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<FeatureRecord> history = AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE);

		// Assert
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.GOVERNANCE, POLICY_KEY, FeatureAction.Added, FeatureScope.Container, null, AcmeProbe.CONTOSO),
				new FeatureRecord(FeatureSeams.GOVERNANCE, POLICY_KEY, FeatureAction.Removed, FeatureScope.Container, null, AcmeVerbs.OWNER),
			],
			history);
		Assert.Empty(AcmeProbe.EffectiveOf(provider, FeatureSeams.GOVERNANCE));
		Assert.Empty(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
	}

	/// <summary>
	/// Verifies that an item that was removed can be added again, and that the registration of the Acme policy follows the log: one registration after the addition, none after the removal, one after the second addition; the features in force
	/// list the item after the addition, not after the removal, and once after the second addition.
	/// </summary>
	[Fact]
	public void AcmePolicy_AddedRemovedAndAddedAgain_FollowsTheLog()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.ConfigureGovernance(static governance => governance.AddAcmePolicy());
		int afterAdd = PolicyRegistrations(services);
		int inForceAfterAdd = AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE).Count;
		_ = builder.ConfigureGovernance(static governance => governance.RemoveAcmePolicy());
		int afterRemove = PolicyRegistrations(services);
		int inForceAfterRemove = AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE).Count;
		_ = builder.ConfigureGovernance(static governance => governance.AddAcmePolicy());
		int afterAddAgain = PolicyRegistrations(services);
		List<FeatureRecord> inForceAfterAddAgain = AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE);

		// Assert
		Assert.Equal([1, 0, 1], [afterAdd, afterRemove, afterAddAgain]);
		Assert.Equal([1, 0], [inForceAfterAdd, inForceAfterRemove]);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, POLICY_KEY, FeatureAction.Added, FeatureScope.Container, null, AcmeVerbs.OWNER), Assert.Single(inForceAfterAddAgain));
	}

	/// <summary>
	/// Verifies that the update of an item that is not there is a problem with fixed text, that nothing is recorded as updated, and that the problem fails the validation of the options of NetTiller.
	/// </summary>
	[Fact]
	public void UpdateAcmePolicy_OfAnItemThatIsNotThere_IsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.UpdateAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, POLICY_KEY, null, FeatureSeverity.Problem, NOTHING_TO_UPDATE_TEXT, AcmeVerbs.OWNER), problem);
		Assert.Empty(AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE));
		Assert.Equal(["NetTiller feature problem on the seam 'governance' (key 'acme-policy.AcmePolicy'): " + NOTHING_TO_UPDATE_TEXT], failure.Failures);
	}

	/// <summary>
	/// Verifies that the update of an item that is in force is recorded as updated with no finding, and that it leaves the features in force as they are.
	/// </summary>
	[Fact]
	public void UpdateAcmePolicy_OfAnItemInForce_IsRecordedWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(static governance => governance.AddAcmePolicy().UpdateAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<FeatureRecord> history = AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE);
		FeatureRecord inForce = Assert.Single(AcmeProbe.EffectiveOf(provider, FeatureSeams.GOVERNANCE));

		// Assert
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated], [.. history.Select(static record => record.Action)]);
		Assert.Equal(FeatureAction.Added, inForce.Action);
		Assert.Empty(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));
	}

	/// <summary>
	/// Verifies that the operations report the outcome to the verb: the removal and the update return true for an item in force and false for an item that is not there.
	/// </summary>
	[Fact]
	public void RemoveAndUpdate_ReturnWhetherTheItemWasThere()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeProbe.PlainBuilder builder = new(services);
		_ = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "present", FeatureScope.Container);

		// Act
		bool updatedPresent = FeatureOperations.Update(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "present", FeatureScope.Container);
		bool updatedAbsent = FeatureOperations.Update(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "absent", FeatureScope.Container);
		bool removedAbsent = FeatureOperations.Remove(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "absent", FeatureScope.Container);
		bool removedPresent = FeatureOperations.Remove(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "present", FeatureScope.Container);

		// Assert
		Assert.Equal([true, false, false, true], [updatedPresent, updatedAbsent, removedAbsent, removedPresent]);
		Assert.Empty(AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE));
	}

	/// <summary>
	/// Verifies that an addition to the whole container that a builder with a service key makes is information that it applies to every credential domain, written for the credential domain of the builder.
	/// </summary>
	[Fact]
	public void AddAcmePolicy_FromAKeyedBuilder_SaysItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureGovernance(static governance => governance.AddAcmePolicy());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding information = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.GOVERNANCE));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, POLICY_KEY, "lab", FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN_TEXT, AcmeVerbs.OWNER), information);
		Assert.Equal(FeatureAction.Added, Assert.Single(AcmeProbe.HistoryOf(provider, FeatureSeams.GOVERNANCE)).Action);
	}
}
