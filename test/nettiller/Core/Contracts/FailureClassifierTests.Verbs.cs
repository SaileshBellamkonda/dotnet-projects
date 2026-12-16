// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

public sealed partial class FailureClassifierTests
{
	#region The verbs

	/// <summary>
	/// Verifies that the classifiers are registered in call order, that the container resolves one chain over them, and that the chain asks them in that order.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_RegistersTheClassifiersInCallOrder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FailureClassifierChain chain = provider.GetRequiredService<FailureClassifierChain>();
		FailureClassification? classification = chain.Classify(new VendorException());

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure), typeof(DecidesReadFailure)], Order(provider));
		Assert.Same(chain, provider.GetRequiredService<FailureClassifierChain>());
		Assert.Equal(NetTillerFailureKind.ConnectFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that the chain follows the other order when the classifiers are added in the other order.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_InTheOtherOrder_TheOtherClassifierDecides()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesReadFailure>().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new VendorException());

		// Assert
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
	}

	/// <summary>
	/// Verifies that adding a classifier twice registers it once and records it once, in the scope of the whole container, under the owner of the core.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_Twice_RegistersAndRecordsOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure)], Order(provider));
		Assert.Equal(
			[new FeatureRecord(FeatureSeams.FAILURE_CLASSIFIER, "DecidesConnectFailure", FeatureAction.Added, FeatureScope.Container, null, FeatureOwners.CORE)],
			catalog.History);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a classifier added from the builder of a credential domain applies to every domain and is information, not a problem.
	/// </summary>
	[Fact]
	public void AddFailureClassifier_FromAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(FindingsOf(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal("lab", finding.Domain);
		Assert.Equal("DecidesConnectFailure", finding.Key);
		Assert.Equal([typeof(DecidesConnectFailure)], Order(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that removing a classifier takes it out of the chain and leaves the order of the others.
	/// </summary>
	[Fact]
	public void RemoveFailureClassifier_TakesTheClassifierOutAndKeepsTheOrderOfTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().AddFailureClassifier<DecidesConnectFailure>().AddFailureClassifier<DecidesReadFailure>().AddFailureClassifier<DecidesNothing>().RemoveFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([typeof(DecidesConnectFailure), typeof(DecidesNothing)], Order(provider));
		Assert.False(catalog.Has(FeatureSeams.FAILURE_CLASSIFIER, "DecidesReadFailure", null));
		Assert.True(catalog.Has(FeatureSeams.FAILURE_CLASSIFIER, "DecidesConnectFailure", null));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that removing a classifier that was never added is information, not a problem.
	/// </summary>
	[Fact]
	public void RemoveFailureClassifier_OfAClassifierThatIsNotThere_IsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol().RemoveFailureClassifier<DecidesReadFailure>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding finding = Assert.Single(FindingsOf(provider));

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Empty(Order(provider));
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the order verb puts the listed classifiers first, in the order listed, and leaves the others in their order.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_MovesTheListedClassifiersToTheFront()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol()
			.AddFailureClassifier<DecidesConnectFailure>()
			.AddFailureClassifier<DecidesReadFailure>()
			.AddFailureClassifier<DecidesNothing>()
			.UpdateFailureClassifierOrder(typeof(DecidesNothing), typeof(DecidesReadFailure));
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FailureClassification? classification = provider.GetRequiredService<FailureClassifierChain>().Classify(new VendorException());

		// Assert
		Assert.Equal([typeof(DecidesNothing), typeof(DecidesReadFailure), typeof(DecidesConnectFailure)], Order(provider));
		Assert.Equal(NetTillerFailureKind.ReadFailed, classification?.Kind);
		Assert.Equal(2, catalog.History.Count(static record => record.Action == FeatureAction.Updated));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that an order that lists a classifier that was never added is a problem with fixed text, while the classifiers that are there are still moved.
	/// </summary>
	[Fact]
	public void UpdateFailureClassifierOrder_WithAClassifierThatIsNotThere_IsAProblemAndMovesTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol()
			.AddFailureClassifier<DecidesConnectFailure>()
			.AddFailureClassifier<DecidesReadFailure>()
			.UpdateFailureClassifierOrder(typeof(DecidesNothing), typeof(DecidesReadFailure));
		ServiceProvider provider = Build(services);

		// Act
		FeatureFinding problem = Assert.Single(FindingsOf(provider));
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("DecidesNothing", problem.Key);
		Assert.Equal("There was nothing to update, so this call changed nothing.", problem.Text);
		Assert.Equal([typeof(DecidesReadFailure), typeof(DecidesConnectFailure)], Order(provider));
		Assert.Single(failure.Failures);
	}

	/// <summary>
	/// Verifies that the verbs refuse missing arguments.
	/// </summary>
	[Fact]
	public void Verbs_WithMissingArguments_Throw()
	{
		// Arrange
		INetTillerBuilder missing = null!;
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords().UseSshLikeProtocol();

		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(() => missing.AddFailureClassifier<DecidesNothing>());
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(() => missing.RemoveFailureClassifier<DecidesNothing>());
		ArgumentNullException order = Assert.Throws<ArgumentNullException>(() => missing.UpdateFailureClassifierOrder(typeof(DecidesNothing)));
		ArgumentNullException types = Assert.Throws<ArgumentNullException>(() => builder.UpdateFailureClassifierOrder(null!));
		ArgumentNullException nothing = Assert.Throws<ArgumentNullException>(() => builder.UpdateFailureClassifierOrder(typeof(DecidesNothing), null!));

		// Assert
		Assert.Equal("builder", add.ParamName);
		Assert.Equal("builder", remove.ParamName);
		Assert.Equal("builder", order.ParamName);
		Assert.Equal("order", types.ParamName);
		Assert.Equal("order", nothing.ParamName);
	}

	#endregion
}
