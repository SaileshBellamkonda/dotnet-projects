// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureRecording.Effective"/> against the feature log that the core keeps: the read agrees with the log, it is a snapshot, and it neither creates the log nor changes a collection that has none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRecordingReadTests
{
	/// <summary>
	/// Verifies that the read on a collection that has no feature log returns an empty list, creates no log, and leaves every registration of the collection as it was.
	/// </summary>
	[Fact]
	public void Effective_OnACollectionWithoutALog_ReturnsEmpty_AndCreatesNoLog()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IActorProvider, NoActorProvider>();
		ServiceDescriptor[] before = [.. services];

		// Act
		IReadOnlyList<FeatureRecord> effective = FeatureRecording.Effective(new BareBuilder(services));

		// Assert
		Assert.Empty(effective);
		Assert.Null(FeatureLog.Find(services));
		Assert.Equal(before, [.. services]);
	}

	/// <summary>
	/// Verifies that the read returns what the log holds as in force: the records of the default groups and of the verbs that ran, and not an item that was removed.
	/// </summary>
	[Fact]
	public void Effective_OnACollectionWithALog_IsTheViewOfTheLog_WithoutTheRemovedItems()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, "kept", FeatureScope.Container);
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, "dropped", FeatureScope.Container);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, "dropped", FeatureScope.Container);

		// Act
		IReadOnlyList<FeatureRecord> effective = FeatureRecording.Effective(builder);

		// Assert
		Assert.Equal(FeatureLog.Find(services)!.Effective(), effective);
		Assert.Equal(["kept"], [.. effective.Where(static record => record.Seam == FeatureSeams.GOVERNANCE).Select(static record => record.Key)]);
		Assert.NotEmpty(effective);
	}

	/// <summary>
	/// Verifies that the list is a snapshot: an item put in force after the read is not in the list that was returned.
	/// </summary>
	[Fact]
	public void Effective_ReturnsASnapshot_ThatLaterCallsDoNotChange()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		IReadOnlyList<FeatureRecord> before = FeatureRecording.Effective(builder);
		int count = before.Count;

		// Act
		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.GOVERNANCE, "later", FeatureScope.Container);

		// Assert
		Assert.Equal(count, before.Count);
		Assert.Equal(count + 1, FeatureRecording.Effective(builder).Count);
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

	// A builder that is not one of the core: a service collection and no credential domain.
	private sealed class BareBuilder(IServiceCollection services) : IFeatureBuilder
	{
		public IServiceCollection Services { get; } = services;

		public string? Name => null;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Only the registration is read, the provider is never built.")]
	private sealed class NoActorProvider : IActorProvider
	{
		public OperationActor? GetActor() => null;
	}
}
