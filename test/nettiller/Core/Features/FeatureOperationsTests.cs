// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureOperations"/>: the one place that decides, from the records in the feature log, whether a call of a verb is information or a problem, and writes the record and the finding.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FeatureOperationsTests
{
	private const string OWNER_A = "Contoso.NetTiller.A";

	private const string OWNER_B = "Contoso.NetTiller.B";

	private const string KEY = "acme-item";

	// The fixed texts of the findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private const string REPLACED_TEXT = "The selection replaced an earlier selection of the same builder.";

	private const string REPLACED_OTHER_OWNER_TEXT = "The selection replaced an earlier selection of the same builder that another package made.";

	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private const string NOTHING_TO_REMOVE_TEXT = "There was nothing to remove.";

	private const string NOTHING_TO_UPDATE_TEXT = "There was nothing to update, so this call changed nothing.";

	private const string EVERY_DOMAIN_TEXT = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	private static INetTillerBuilder Keyed(ServiceCollection services, string key) => services.AddNetTillerWithoutDefaultRecords(serviceKey: key);

	#region Select

	/// <summary>
	/// Verifies that a first selection is recorded as selected and has no finding.
	/// </summary>
	[Fact]
	public void Select_WithNoEarlierSelection_RecordsSelected_AndNoFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		FeatureOperations.Select(builder, OWNER_A, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, KEY, FeatureAction.Selected, FeatureScope.Container, null, OWNER_A), Assert.Single(log.History));
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that a selection that takes the place of an earlier selection of the same builder is recorded as replaced, with information and not a problem.
	/// </summary>
	[Fact]
	public void Select_ReplacingAnEarlierSelectionOfTheSameBuilder_RecordsReplaced_AndInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		FeatureOperations.Select(builder, OWNER_A, FeatureSeams.LEASE_COORDINATOR, "first", FeatureScope.Container);

		// Act
		FeatureOperations.Select(builder, OWNER_A, FeatureSeams.LEASE_COORDINATOR, "second", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], log.History.Select(static record => record.Action));
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "second", null, FeatureSeverity.Information, REPLACED_TEXT, OWNER_A), Assert.Single(log.Findings));
	}

	/// <summary>
	/// Verifies that a selection that replaces the selection of another owner in the same builder is information that says another package made the earlier one.
	/// </summary>
	[Fact]
	public void Select_ReplacingASelectionOfAnotherOwnerInTheSameBuilder_RecordsInformationNamingAnotherPackage()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = Keyed(services, "lab");
		FeatureOperations.Select(builder, OWNER_A, FeatureSeams.CREDENTIAL_PROVIDER, "vault", FeatureScope.Domain);

		// Act
		FeatureOperations.Select(builder, OWNER_B, FeatureSeams.CREDENTIAL_PROVIDER, "file", FeatureScope.Domain);

		// Assert
		FeatureFinding finding = Assert.Single(FeatureLog.For(services).Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.CREDENTIAL_PROVIDER, "file", "lab", FeatureSeverity.Information, REPLACED_OTHER_OWNER_TEXT, OWNER_B), finding);
	}

	/// <summary>
	/// Verifies that an exclusive selection of the whole container, made from a builder other than the one that made the earlier selection, is a problem.
	/// </summary>
	[Fact]
	public void Select_OnAContainerSeamFromAnotherBuilder_RecordsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureOperations.Select(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.LEASE_COORDINATOR, "first", FeatureScope.Container);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OWNER_A, FeatureSeams.LEASE_COORDINATOR, "second", FeatureScope.Container);

		// Assert
		FeatureFinding finding = Assert.Single(FeatureLog.For(services).Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "second", "lab", FeatureSeverity.Problem, TWO_BUILDERS_TEXT, OWNER_A), finding);
	}

	/// <summary>
	/// Verifies that a selection of a credential domain never meets the selection of another domain: the domains select independently, and neither selection has a finding.
	/// </summary>
	[Fact]
	public void Select_OnADomainSeamInAnotherDomain_LeavesTheOtherDomainAlone()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureOperations.Select(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.CREDENTIAL_PROVIDER, "vault", FeatureScope.Domain);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OWNER_B, FeatureSeams.CREDENTIAL_PROVIDER, "file", FeatureScope.Domain);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.Findings);
		Assert.Equal(2, log.Effective().Count);
	}

	/// <summary>
	/// Verifies that a seam that is not well known is additive: selections from two builders and two owners both stay in force and write no finding.
	/// </summary>
	[Fact]
	public void Select_OnASeamThatIsNotWellKnown_IsAdditive()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureOperations.Select(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, "contoso-widgets", "widget-one", FeatureScope.Container);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OWNER_B, "contoso-widgets", "widget-two", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.Findings);
		Assert.Equal(["widget-one", "widget-two"], log.Effective().Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that on an exclusive-per-key seam the selections of the container exclude each other by key only: a second key from another builder is no replacement and has no finding, whereas the same key from another builder is a problem.
	/// </summary>
	[Fact]
	public void Select_OnAnExclusivePerKeySeamOfTheContainer_JudgesTheKeyOnly()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureOperations.Select(services.AddNetTillerWithoutDefaultRecords(), OWNER_A, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureScope.Container);

		// Act
		FeatureOperations.Select(Keyed(services, "lab"), OWNER_A, FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureScope.Container);
		FeatureOperations.Select(Keyed(services, "lab"), OWNER_A, FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		FeatureFinding finding = Assert.Single(log.Findings);
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("ssh", finding.Key);
		Assert.Equal(2, log.Effective().Count);
	}

	#endregion

	#region Scope and arguments

	/// <summary>
	/// Verifies that the operations write for the scope of the item, which is what the log answers for: a domain item is in force only in its own domain, a container item from every builder.
	/// </summary>
	[Fact]
	public void Add_AnswersForTheScopeOfTheItem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		_ = Keyed(services, "lab");
		_ = FeatureOperations.Add(shared, OWNER_A, FeatureSeams.TRANSCRIPT_SINK, "file", FeatureScope.Domain);
		_ = FeatureOperations.Add(shared, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container);

		// Act
		FeatureLog log = FeatureLog.For(services);

		// Assert
		Assert.NotNull(log.InForce(FeatureSeams.TRANSCRIPT_SINK, "FILE", FeatureScope.Domain, null));
		Assert.Null(log.InForce(FeatureSeams.TRANSCRIPT_SINK, "file", FeatureScope.Domain, "lab"));
		Assert.Null(log.InForce(FeatureSeams.TRANSCRIPT_SINK, "file", FeatureScope.Container, null));
		Assert.NotNull(log.InForce(FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container, "lab"));
	}

	/// <summary>
	/// Verifies that a seam, key or owner outside the name grammar is refused with fixed text before anything is written, by every operation.
	/// </summary>
	/// <param name="name">A name that is not valid.</param>
	[Theory]
	[InlineData("a b")]
	[InlineData("")]
	[InlineData("é")]
	public void Operations_WithANameThatIsNotValid_ThrowAndWriteNothing(string name)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => FeatureOperations.Select(builder, OWNER_A, FeatureSeams.LEASE_COORDINATOR, name, FeatureScope.Container));
		_ = Assert.Throws<ArgumentException>(() => _ = FeatureOperations.Add(builder, name, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentException>(() => _ = FeatureOperations.Remove(builder, OWNER_A, name, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentException>(() => _ = FeatureOperations.Update(builder, OWNER_A, FeatureSeams.GOVERNANCE, name, FeatureScope.Container));
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that every operation refuses a null builder or a null name.
	/// </summary>
	[Fact]
	public void Operations_WithNullArguments_Throw()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => FeatureOperations.Select(null!, OWNER_A, FeatureSeams.LEASE_COORDINATOR, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentNullException>(() => _ = FeatureOperations.Add(null!, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentNullException>(() => _ = FeatureOperations.Remove(null!, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentNullException>(() => _ = FeatureOperations.Update(null!, OWNER_A, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
		_ = Assert.Throws<ArgumentNullException>(() => _ = FeatureOperations.Add(builder, null!, FeatureSeams.GOVERNANCE, KEY, FeatureScope.Container));
	}

	#endregion

	#region The update of what is always there and the keys of a type

	/// <summary>
	/// Verifies that the update of an implementation that is always there is recorded without asking the log, and writes no problem for an item the log does not hold.
	/// </summary>
	[Fact]
	public void UpdateBuiltIn_OfAnItemTheLogDoesNotHold_IsRecordedAndIsNoProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		FeatureOperations.UpdateBuiltIn(builder, OWNER_A, FeatureSeams.GOVERNANCE, "built-in", FeatureScope.Container);

		// Assert
		FeatureLog log = FeatureLog.For(services);
		Assert.Equal(new FeatureRecord(FeatureSeams.GOVERNANCE, "built-in", FeatureAction.Updated, FeatureScope.Container, null, OWNER_A), Assert.Single(log.History));
		Assert.Empty(log.Findings);
	}

	/// <summary>
	/// Verifies that the update of a built-in of the whole container that a keyed builder makes is information that it applies to every credential domain.
	/// </summary>
	[Fact]
	public void UpdateBuiltIn_FromAKeyedBuilderOfAContainerSeam_RecordsInformation()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		FeatureOperations.UpdateBuiltIn(Keyed(services, "lab"), OWNER_A, FeatureSeams.GOVERNANCE, "built-in", FeatureScope.Container);

		// Assert
		FeatureFinding finding = Assert.Single(FeatureLog.For(services).Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.GOVERNANCE, "built-in", "lab", FeatureSeverity.Information, EVERY_DOMAIN_TEXT, OWNER_A), finding);
	}

	/// <summary>
	/// Verifies that a key is given to a type once on a seam: the same type gets the same key on every call, and a second type that would get the same name gets a key of its own, so that two types never share a key.
	/// </summary>
	[Fact]
	public void KeyOf_GivesEachTypeAKeyOfItsOwnOnASeam()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		string first = FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, typeof(Widget));
		string again = FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, typeof(Widget));
		string kinded = FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, "acme-policy", typeof(Widget));
		string namesake = FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, typeof(Namesake.Widget));

		// Assert
		Assert.Equal("Widget", first);
		Assert.Equal(first, again);
		Assert.Equal("acme-policy.Widget", kinded);
		Assert.NotEqual(first, namesake);
		Assert.StartsWith("Widget-", namesake, StringComparison.Ordinal);
		Assert.True(FeatureNames.IsValidName(namesake));
	}

	/// <summary>
	/// Verifies that the keys of a type refuse a missing builder, seam or type with the parameter name.
	/// </summary>
	[Fact]
	public void KeyOf_WithAMissingArgument_Throws()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		Assert.Throws<ArgumentNullException>("builder", () => FeatureOperations.KeyOf(null!, FeatureSeams.GOVERNANCE, typeof(Widget)));
		Assert.Throws<ArgumentNullException>("seam", () => FeatureOperations.KeyOf(builder, null!, typeof(Widget)));
		Assert.Throws<ArgumentNullException>("type", () => FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, null!));
		Assert.Throws<ArgumentNullException>("builder", () => FeatureOperations.KeyOf(null!, FeatureSeams.GOVERNANCE, "acme-policy", typeof(Widget)));
		Assert.Throws<ArgumentNullException>("seam", () => FeatureOperations.KeyOf(builder, null!, "acme-policy", typeof(Widget)));
		Assert.Throws<ArgumentNullException>("type", () => FeatureOperations.KeyOf(builder, FeatureSeams.GOVERNANCE, "acme-policy", null!));
	}

	#endregion

	// Only the types are read, they are never created: two types of one simple name.
	[SuppressMessage("Performance", "CA1812", Justification = "Only the type is read.")]
	private sealed class Widget;

	private static class Namesake
	{
		[SuppressMessage("Performance", "CA1812", Justification = "Only the type is read.")]
		internal sealed class Widget;
	}
}
