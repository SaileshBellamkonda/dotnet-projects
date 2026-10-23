// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of what the feature log does with the selections that a package outside NetTiller makes on an exclusive seam of the container (the actor provider), through the public <see cref="FeatureOperations.Select"/>: a selection
/// from a second builder is a reported problem, a selection from the same builder replaces the earlier one with information whoever the owner is.
/// </summary>
public sealed class AcmeExclusiveSeamTests
{
	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of these tests.
	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private const string REPLACED_TEXT = "The selection replaced an earlier selection of the same builder.";

	private const string REPLACED_OTHER_OWNER_TEXT = "The selection replaced an earlier selection of the same builder that another package made.";

	private const string ACME_KEY = "AcmeActorProvider";

	private const string CONTOSO_KEY = "ContosoActorProvider";

	/// <summary>
	/// Verifies that the first selection of the seam is recorded as selected, with no finding, and that it is the one in force.
	/// </summary>
	[Fact]
	public void UseAcmeActorProvider_AsTheFirstSelection_IsSelectedWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<FeatureRecord> history = AcmeProbe.HistoryOf(provider, FeatureSeams.ACTOR_PROVIDER);
		List<FeatureRecord> inForce = AcmeProbe.EffectiveOf(provider, FeatureSeams.ACTOR_PROVIDER);

		// Assert
		Assert.Equal([new FeatureRecord(FeatureSeams.ACTOR_PROVIDER, ACME_KEY, FeatureAction.Selected, FeatureScope.Container, null, AcmeVerbs.OWNER)], history);
		Assert.Equal(history, inForce);
		Assert.Empty(AcmeProbe.FindingsOf(provider, FeatureSeams.ACTOR_PROVIDER));
		_ = Assert.IsType<AcmeVerbs.AcmeActorProvider>(provider.GetRequiredService<IActorProvider>());
	}

	/// <summary>
	/// Verifies that a selection from a second builder, made by another package, is a problem with fixed text that carries the key, the credential domain and the owner of the later selection, that the later selection is the one in force,
	/// and that the problem fails the validation of the options of NetTiller.
	/// </summary>
	[Fact]
	public void UseAcmeActorProvider_FromTwoBuilders_ReportsAProblemWithFixedText_AndFailsTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider();
		_ = services.AddNetTiller(serviceKey: "lab").UseContosoActorProvider();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.ACTOR_PROVIDER));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.ACTOR_PROVIDER, CONTOSO_KEY, "lab", FeatureSeverity.Problem, TWO_BUILDERS_TEXT, AcmeProbe.CONTOSO), problem);
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.ACTOR_PROVIDER, ACME_KEY, FeatureAction.Selected, FeatureScope.Container, null, AcmeVerbs.OWNER),
				new FeatureRecord(FeatureSeams.ACTOR_PROVIDER, CONTOSO_KEY, FeatureAction.Replaced, FeatureScope.Container, "lab", AcmeProbe.CONTOSO),
			],
			AcmeProbe.HistoryOf(provider, FeatureSeams.ACTOR_PROVIDER));
		Assert.Equal(CONTOSO_KEY, Assert.Single(AcmeProbe.EffectiveOf(provider, FeatureSeams.ACTOR_PROVIDER)).Key);
		Assert.Equal(
			["NetTiller feature problem on the seam 'actor-provider' (key 'ContosoActorProvider'): " + TWO_BUILDERS_TEXT],
			failure.Failures);
	}

	/// <summary>
	/// Verifies that the same verb of one package, called from two builders, is a problem as well, because the rule is about the builders and not about the owner or the key.
	/// </summary>
	[Fact]
	public void UseAcmeActorProvider_FromTwoBuildersWithTheSameKey_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider();
		_ = services.AddNetTiller(serviceKey: "lab").UseAcmeActorProvider();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding problem = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.ACTOR_PROVIDER));

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(ACME_KEY, problem.Key);
		Assert.Equal("lab", problem.Domain);
		Assert.Equal(AcmeVerbs.OWNER, problem.Owner);
		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
	}

	/// <summary>
	/// Verifies that a second selection from the same builder replaces the first with information that says the earlier selection was the same builder's, that one item stays in force, and that the options still validate.
	/// </summary>
	[Fact]
	public void UseAcmeActorProvider_TwiceFromOneBuilder_ReplacesWithInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider().UseAcmeActorProvider();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding information = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.ACTOR_PROVIDER));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.ACTOR_PROVIDER, ACME_KEY, null, FeatureSeverity.Information, REPLACED_TEXT, AcmeVerbs.OWNER), information);
		Assert.Equal(
			[FeatureAction.Selected, FeatureAction.Replaced],
			[.. AcmeProbe.HistoryOf(provider, FeatureSeams.ACTOR_PROVIDER).Select(static record => record.Action)]);
		_ = Assert.Single(AcmeProbe.EffectiveOf(provider, FeatureSeams.ACTOR_PROVIDER));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that a selection that replaces the selection of another owner, in the same builder, is information that names another package, that the later owner holds the seam, and that the options still validate.
	/// </summary>
	[Fact]
	public void UseAcmeActorProvider_AfterAnotherOwnerOnOneBuilder_ReplacesWithInformationThatNamesAnotherPackage()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseContosoActorProvider().UseAcmeActorProvider();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureFinding information = Assert.Single(AcmeProbe.FindingsOf(provider, FeatureSeams.ACTOR_PROVIDER));
		FeatureRecord inForce = Assert.Single(AcmeProbe.EffectiveOf(provider, FeatureSeams.ACTOR_PROVIDER));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.ACTOR_PROVIDER, ACME_KEY, null, FeatureSeverity.Information, REPLACED_OTHER_OWNER_TEXT, AcmeVerbs.OWNER), information);
		Assert.Equal(new FeatureRecord(FeatureSeams.ACTOR_PROVIDER, ACME_KEY, FeatureAction.Replaced, FeatureScope.Container, null, AcmeVerbs.OWNER), inForce);
		_ = Assert.IsType<AcmeVerbs.AcmeActorProvider>(provider.GetRequiredService<IActorProvider>());
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that an owner, a seam or a key outside the name grammar is refused before anything is recorded, and that a missing builder is refused with the parameter name.
	/// </summary>
	[Fact]
	public void Select_WithANameOutsideTheGrammar_ThrowsAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		ArgumentException owner = Assert.Throws<ArgumentException>(() => FeatureOperations.Select(builder, "not an owner", FeatureSeams.ACTOR_PROVIDER, ACME_KEY, FeatureScope.Container));
		ArgumentException seam = Assert.Throws<ArgumentException>(() => FeatureOperations.Select(builder, AcmeVerbs.OWNER, "not/a/seam", ACME_KEY, FeatureScope.Container));
		ArgumentException key = Assert.Throws<ArgumentException>(() => FeatureOperations.Select(builder, AcmeVerbs.OWNER, FeatureSeams.ACTOR_PROVIDER, string.Empty, FeatureScope.Container));
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => FeatureOperations.Select(null!, AcmeVerbs.OWNER, FeatureSeams.ACTOR_PROVIDER, ACME_KEY, FeatureScope.Container));

		// Assert
		Assert.Equal("owner", owner.ParamName);
		Assert.Equal("seam", seam.ParamName);
		Assert.Equal("key", key.ParamName);
		Assert.Equal("builder", missing.ParamName);
		Assert.Empty(AcmeProbe.InForceAt(builder, FeatureSeams.ACTOR_PROVIDER));
	}
}
