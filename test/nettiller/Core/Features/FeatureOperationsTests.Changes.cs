// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class FeatureOperationsTests
{
	#region Add

	/// <summary>
	/// Verifies that an item that is not there is added, recorded as added, and reported to the caller.
	/// </summary>
	[Fact]
	public void Add_OfANewItem_RecordsAdded_AndReturnsTrue()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		bool added = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(added);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, KEY, FeatureAction.Added, FeatureScope.Container, null, OWNER_A), Assert.Single(log.History));
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that adding an item that the same owner added to the same builder changes nothing: no record, no finding.
	/// </summary>
	[Fact]
	public void Add_OfTheSameItemByTheSameOwner_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		bool added = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.False(added);
		FeatureLog log = FeatureLog.For(services);
		_ = Assert.Single(log.History);
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that adding an existing key from another owner is a problem and changes nothing else: the first owner's record stays in force and the call writes no record.
	/// </summary>
	[Fact]
	public void Add_OfAnItemOfAnotherOwner_RecordsAProblem_AndNoRecord()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Act
		bool added = FeatureOperations.Add(builder, OWNER_B, FeatureSeams.DRIVER, KEY, FeatureScope.Container);

		// Assert
		Assert.False(added);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(OWNER_A, Assert.Single(log.History).Owner);
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, KEY, null, FeatureSeverity.Problem, ADDED_TEXT, OWNER_B), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that a verb of the whole container that a keyed builder calls is information that it applies to every domain, and that it is recorded all the same.
	/// </summary>
	[Fact]
	public void Add_FromAKeyedBuilderToAContainerSeam_RecordsInformation_AndTheRecord()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = Keyed(services, "lab");

		// Act
		bool added = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(added);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal("lab", Assert.Single(log.History).Domain);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KEY, "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, OWNER_A), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that the same verb called from the default builder has no finding, because the default builder is the one the container is meant to be configured from.
	/// </summary>
	[Fact]
	public void Add_FromTheDefaultBuilderToAContainerSeam_RecordsNoFinding()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = FeatureOperations.Add(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.Empty(FeatureLog.For(services).Findings);
	}

	/// <summary>
	/// Verifies that an item of a credential domain is another item in another domain: the same key from another owner in another domain is no clash.
	/// </summary>
	[Fact]
	public void Add_OfAnItemOfADomain_IsAnotherItemInAnotherDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = FeatureOperations.Add(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.TRANSCRIPT_SINK, KEY, FeatureScope.Domain);

		// Act
		bool added = FeatureOperations.Add(Keyed(services, "lab"), OWNER_B, FeatureSeams.TRANSCRIPT_SINK, KEY, FeatureScope.Domain);

		// Assert
		Assert.True(added);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(2, log.History.Count);
		Assert.Empty(log.Findings);
	}

	#endregion

	#region Remove

	/// <summary>
	/// Verifies that removing an item that is in force records the removal and takes the item out of the view.
	/// </summary>
	[Fact]
	public void Remove_OfAnItemInForce_RecordsRemoved_AndReturnsTrue()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		bool removed = FeatureOperations.Remove(builder, OWNER_B, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(removed);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Added, FeatureAction.Removed], log.History.Select(static record => record.Action));
		Assert.Empty(log.Effective());
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that removing an item that is not there is information and not a problem, and writes no record, because nothing changed.
	/// </summary>
	[Fact]
	public void Remove_OfAnAbsentItem_RecordsInformation_AndNoRecord()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		bool removed = FeatureOperations.Remove(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.False(removed);
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KEY, null, FeatureSeverity.Information, NOTHING_TO_REMOVE_TEXT, OWNER_A), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that removing a container item from a keyed builder is information that it applies to every domain, besides the removal.
	/// </summary>
	[Fact]
	public void Remove_FromAKeyedBuilderOfAContainerSeam_RecordsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = FeatureOperations.Add(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		bool removed = FeatureOperations.Remove(Keyed(services, "lab"), OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(removed);
		FeatureFinding finding = Assert.Single(FeatureLog.For(services).Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KEY, "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, OWNER_A), finding);
	}

	#endregion

	#region Update

	/// <summary>
	/// Verifies that updating an item that is in force records the update, without changing which record is in force.
	/// </summary>
	[Fact]
	public void Update_OfAnItemInForce_RecordsUpdated_AndReturnsTrue()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		_ = FeatureOperations.Add(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		bool updated = FeatureOperations.Update(builder, OWNER_B, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(updated);
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Added, FeatureAction.Updated], log.History.Select(static record => record.Action));
		Assert.Equal(OWNER_A, Assert.Single(log.Effective()).Owner);
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that updating an item that is not there is a problem, and writes no record, because a verb that the host called must not do nothing without saying so.
	/// </summary>
	[Fact]
	public void Update_OfAnAbsentItem_RecordsAProblem_AndNoRecord()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		bool updated = FeatureOperations.Update(builder, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.False(updated);
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KEY, null, FeatureSeverity.Problem, NOTHING_TO_UPDATE_TEXT, OWNER_A), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that updating a container item from a keyed builder is information that it applies to every domain, besides the update.
	/// </summary>
	[Fact]
	public void Update_FromAKeyedBuilderOfAContainerSeam_RecordsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		_ = FeatureOperations.Add(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		bool updated = FeatureOperations.Update(Keyed(services, "lab"), OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Assert
		Assert.True(updated);
		FeatureFinding finding = Assert.Single(FeatureLog.For(services).Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, KEY, "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, OWNER_A), finding);
	}

	#endregion
}
