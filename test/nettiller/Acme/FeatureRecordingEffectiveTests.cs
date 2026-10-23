// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of <see cref="FeatureRecording.Effective"/>, the read that a verb makes at registration time, before any provider exists: it lists the features in force on the service collection of a builder, and it never writes to the collection.
/// </summary>
public sealed class FeatureRecordingEffectiveTests
{
	/// <summary>
	/// Verifies that the read on a collection where nothing was recorded returns an empty list, and that the collection is left as it was: the same registrations and no feature catalog, log or validation of features added.
	/// </summary>
	[Fact]
	public void Effective_OnACollectionWithNothingRecorded_ReturnsEmpty_AndLeavesTheCollectionUnchanged()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IActorProvider, AcmeVerbs.AcmeActorProvider>();
		ServiceDescriptor[] before = [.. services];
		AcmeProbe.PlainBuilder builder = new(services);

		// Act
		IReadOnlyList<FeatureRecord> first = FeatureRecording.Effective(builder);
		IReadOnlyList<FeatureRecord> second = FeatureRecording.Effective(builder);

		// Assert
		Assert.Empty(first);
		Assert.Empty(second);
		Assert.Equal(before, [.. services]);
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(FeatureCatalog));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType.Name.Contains("FeatureLog", StringComparison.Ordinal) || descriptor.ServiceType.Name.Contains("FeatureValidation", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the read lists the features in force in the order they were put in force, and leaves out an item that was removed.
	/// </summary>
	[Fact]
	public void Effective_AfterTheOperationsRan_ListsTheItemsInForceInTheOrderTheyWerePutInForce()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeProbe.PlainBuilder builder = new(services);
		_ = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "first", FeatureScope.Container);
		_ = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "second", FeatureScope.Container);
		_ = FeatureOperations.Add(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "third", FeatureScope.Container);

		// Act
		string[] all = [.. AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE).Select(static record => record.Key)];
		_ = FeatureOperations.Remove(builder, AcmeVerbs.OWNER, FeatureSeams.GOVERNANCE, "second", FeatureScope.Container);
		string[] afterRemoval = [.. AcmeProbe.InForceAt(builder, FeatureSeams.GOVERNANCE).Select(static record => record.Key)];

		// Assert
		Assert.Equal(["first", "second", "third"], all);
		Assert.Equal(["first", "third"], afterRemoval);
	}

	/// <summary>
	/// Verifies that a verb that reads at registration sees what another package put in force before it, with the owner of that package, and that the read changes nothing on the collection.
	/// </summary>
	[Fact]
	public void Effective_ReadByAVerb_SeesWhatAnotherPackageDidBefore()
	{
		// Arrange
		ServiceCollection services = new();
		List<FeatureRecord> seen = [];
		int descriptorsWhenRead = -1;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureGovernance(governance =>
		{
			_ = FeatureOperations.Add(governance, AcmeProbe.CONTOSO, FeatureSeams.GOVERNANCE, "contoso-policy", FeatureScope.Container);
			descriptorsWhenRead = services.Count;
			seen = AcmeProbe.InForceAt(governance, FeatureSeams.GOVERNANCE);
		});

		// Assert
		Assert.Equal([new FeatureRecord(FeatureSeams.GOVERNANCE, "contoso-policy", FeatureAction.Added, FeatureScope.Container, null, AcmeProbe.CONTOSO)], seen);
		Assert.Equal(descriptorsWhenRead, services.Count);
	}

	/// <summary>
	/// Verifies that the read at registration and the catalog of the built provider agree on a seam: what a verb saw is what the host sees.
	/// </summary>
	[Fact]
	public void Effective_AtTheEndOfRegistration_IsWhatTheCatalogListsAfterTheBuild()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider();
		List<FeatureRecord> atRegistration = AcmeProbe.InForceAt(builder, FeatureSeams.ACTOR_PROVIDER);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<FeatureRecord> inTheCatalog = AcmeProbe.EffectiveOf(provider, FeatureSeams.ACTOR_PROVIDER);

		// Assert
		_ = Assert.Single(atRegistration);
		Assert.Equal(atRegistration, inTheCatalog);
	}

	/// <summary>
	/// Verifies that the read is the same for a builder with a service key as for the default builder, because the features in force belong to the service collection.
	/// </summary>
	[Fact]
	public void Effective_FromAKeyedBuilder_ListsTheFeaturesOfEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder defaultBuilder = services.AddNetTillerWithDefaultDrivers().UseAcmeActorProvider();
		INetTillerBuilder keyedBuilder = services.AddNetTiller(serviceKey: "lab");

		// Act
		List<FeatureRecord> fromDefault = AcmeProbe.InForceAt(defaultBuilder, FeatureSeams.ACTOR_PROVIDER);
		List<FeatureRecord> fromKeyed = AcmeProbe.InForceAt(keyedBuilder, FeatureSeams.ACTOR_PROVIDER);

		// Assert
		_ = Assert.Single(fromDefault);
		Assert.Equal(fromDefault, fromKeyed);
	}

	/// <summary>
	/// Verifies that a missing builder is refused with the name of the parameter.
	/// </summary>
	[Fact]
	public void Effective_WithANullBuilder_Throws()
	{
		// Arrange
		IFeatureBuilder? builder = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => FeatureRecording.Effective(builder!));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}
}
