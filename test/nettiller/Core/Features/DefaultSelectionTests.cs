// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the choice of a default group: <see cref="FeatureOperations.SelectDefault"/> lists an implementation as the choice of the library, and a selection that comes later takes its place without a finding and without being a
/// conflict of two builders.
/// </summary>
/// <remarks>
/// <para>
/// The tests start from a latch that records nothing, so that the log holds only what a test writes.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultSelectionTests
{
	private const string OWNER = "Contoso.NetTiller.Defaults";

	private const string OTHER_OWNER = "Contoso.NetTiller.Other";

	private const string KEY = "default-leases";

	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private const string REPLACED_TEXT = "The selection replaced an earlier selection of the same builder.";

	private static INetTillerBuilder Keyed(ServiceCollection services, string key) => services.AddNetTillerWithoutDefaultRecords(serviceKey: key);

	/// <summary>
	/// Verifies that the choice of a default group is a record of the history, selected, in the scope it was made for, and that it writes no finding.
	/// </summary>
	[Fact]
	public void SelectDefault_WithNothingInForce_RecordsSelected_AndNoFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, KEY, FeatureAction.Selected, FeatureScope.Container, null, OWNER), Assert.Single(log.History));
		Assert.Equal(log.History, log.Effective());
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that the choice of a default group registers the log with its hooks, like every other record, so that a collection with defaults has the validator and the startup report.
	/// </summary>
	[Fact]
	public void SelectDefault_OnACollectionWithoutALog_RegistersTheLogAndItsValidator()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		Assert.Null(FeatureLog.Find(services));

		// Act
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Assert
		Assert.NotNull(FeatureLog.Find(services));
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && descriptor.ImplementationType == typeof(FeatureValidator));
	}

	/// <summary>
	/// Verifies that a selection from the builder that applied the defaults takes the place of the default as a replacement, and that the replacement of a default is not a selection that was replaced: there is no finding.
	/// </summary>
	[Fact]
	public void Select_ReplacingADefault_RecordsReplaced_AndNoFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Act
		FeatureOperations.Select(builder, OTHER_OWNER, FeatureSeams.LEASE_COORDINATOR, "host-leases", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], log.History.Select(static record => record.Action));
		Assert.Equal("host-leases", Assert.Single(log.Effective()).Key);
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that a default of the whole container is no selection of the builder that applied it: a keyed builder that selects after it takes its place without a problem, and the record says which builder made it.
	/// </summary>
	[Fact]
	public void Select_ReplacingADefaultFromAnotherBuilder_IsNotAConflict()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureOperations.SelectDefault(services.AddNetTillerWithoutDefaultRecords(), OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OTHER_OWNER, FeatureSeams.LEASE_COORDINATOR, "host-leases", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, "host-leases", FeatureAction.Replaced, FeatureScope.Container, "lab", OTHER_OWNER), Assert.Single(log.Effective()));
		Assert.Empty(log.Findings);
		Assert.Empty(log.OpenProblems);
	}

	/// <summary>
	/// Verifies that the choice of a default is a default only until a selection takes its place: the selection that took it is an ordinary one, so a third builder that selects after it is a conflict of two builders.
	/// </summary>
	[Fact]
	public void Select_AfterTheSelectionThatReplacedTheDefault_FromAnotherBuilder_IsAConflict()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);
		FeatureOperations.Select(builder, OTHER_OWNER, FeatureSeams.LEASE_COORDINATOR, "first-host", FeatureScope.Container);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OTHER_OWNER, FeatureSeams.LEASE_COORDINATOR, "second-host", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "second-host", "lab", FeatureSeverity.Problem, TWO_BUILDERS_TEXT, OTHER_OWNER), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that the same implementation selected again by a host takes the default's place as the same item: it is a replacement, it is in force once, and it is no longer a default, so its own repeat is reported.
	/// </summary>
	[Fact]
	public void Select_OfTheDefaultItself_ReplacesItAndEndsTheDefault()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Act
		FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);
		FeatureOperations.Select(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced, FeatureAction.Replaced], log.History.Select(static record => record.Action));
		_ = Assert.Single(log.Effective());
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, KEY, null, FeatureSeverity.Information, REPLACED_TEXT, OWNER), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that the choice of a default for a credential domain is replaced by a selection of the same domain without a finding, and that it takes nothing from the other domains.
	/// </summary>
	[Fact]
	public void Select_ReplacingADefaultOfACredentialDomain_LeavesTheOtherDomainsAlone()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder labBuilder = Keyed(services, "lab");
		INetTillerBuilder prodBuilder = Keyed(services, "prod");
		FeatureOperations.SelectDefault(labBuilder, OWNER, FeatureSeams.DEVICE_TYPE_DETECTOR, KEY, FeatureScope.Domain);
		FeatureOperations.SelectDefault(prodBuilder, OWNER, FeatureSeams.DEVICE_TYPE_DETECTOR, KEY, FeatureScope.Domain);

		// Act
		FeatureOperations.Select(labBuilder, OTHER_OWNER, FeatureSeams.DEVICE_TYPE_DETECTOR, "host-detector", FeatureScope.Domain);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, "host-detector", FeatureAction.Replaced, FeatureScope.Domain, "lab", OTHER_OWNER),
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, KEY, FeatureAction.Selected, FeatureScope.Domain, "prod", OWNER),
			],
			log.Effective().OrderBy(static record => record.Domain, StringComparer.Ordinal));
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that a default that takes the place of an item that was in force already is recorded as a replacement, so the history shows what it took over.
	/// </summary>
	[Fact]
	public void SelectDefault_OverAnItemInForce_RecordsReplaced()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.Select(builder, OTHER_OWNER, FeatureSeams.LEASE_COORDINATOR, "first-host", FeatureScope.Container);

		// Act
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], log.History.Select(static record => record.Action));
		Assert.Equal(KEY, Assert.Single(log.Effective()).Key);
	}

	/// <summary>
	/// Verifies what the log reports as superseded by a selection: all the items in force that it takes the place of, and, apart from them, the ones that a default did not put in force.
	/// </summary>
	[Fact]
	public void SupersededExceptDefaults_WithADefaultInForce_LeavesTheDefaultOut()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.SelectDefault(builder, OWNER, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);
		FeatureLog log = FeatureLog.For(services);
		FeatureRecord selection = new(FeatureSeams.LEASE_COORDINATOR, "host-leases", FeatureAction.Selected, FeatureScope.Container, "lab", OTHER_OWNER);

		// Act
		IReadOnlyList<FeatureRecord> all = log.Superseded(selection);
		IReadOnlyList<FeatureRecord> hosts = log.SupersededExceptDefaults(selection);

		// Assert
		Assert.Equal(KEY, Assert.Single(all).Key);
		Assert.Empty(hosts);
	}

	/// <summary>
	/// Verifies that the arguments of the choice of a default are checked like those of a selection: no builder, and names that are outside the name grammar.
	/// </summary>
	/// <param name="problem">Which argument is wrong.</param>
	[Theory]
	[InlineData("builder")]
	[InlineData("owner")]
	[InlineData("seam")]
	[InlineData("key")]
	public void SelectDefault_WithAnArgumentThatIsWrong_Throws(string problem)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder? builder = problem == "builder" ? null : services.AddNetTillerWithoutDefaultRecords();
		string owner = problem == "owner" ? "not valid!" : OWNER;
		string seam = problem == "seam" ? "not valid!" : FeatureSeams.LEASE_COORDINATOR;
		string key = problem == "key" ? "not valid!" : KEY;

		// Act
		Exception failure = Assert.ThrowsAny<ArgumentException>(() => FeatureOperations.SelectDefault(builder!, owner, seam, key, FeatureScope.Container));

		// Assert
		Assert.Equal(problem, ((ArgumentException)failure).ParamName);
	}
}
