// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureLog"/> and of the helpers that write to it, <see cref="FeatureRecording.RecordFeature{TBuilder}"/> and <see cref="FeatureRecording.RecordFinding{TBuilder}"/>: one log for each
/// service collection, a record from a verb written outside NetTiller, the owner constant, the scope of each record and the checks of the arguments.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureLogTests
{
	#region One log for each service collection

	/// <summary>
	/// Verifies that a collection nothing was recorded in has no log, so looking for one creates nothing.
	/// </summary>
	[Fact]
	public void Find_WhenNothingWasRecorded_ReturnsNullAndRegistersNothing()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		FeatureLog? found = FeatureLog.Find(services);

		// Assert
		Assert.Null(found);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that the log is found or added: the second call returns the first log, the log is registered once as an instance, and the catalog over it is registered once.
	/// </summary>
	[Fact]
	public void For_CalledTwice_ReturnsTheSameLogAndRegistersItOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		FeatureLog first = FeatureLog.For(services);
		FeatureLog second = FeatureLog.For(services);

		// Assert
		Assert.Same(first, second);
		Assert.Same(first, FeatureLog.Find(services));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(FeatureLog));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(FeatureCatalog));
	}

	/// <summary>
	/// Verifies that looking for the log registers the log and the catalog and nothing else: the validators, the check on start and the hook that logs the catalog come with the first thing that is written.
	/// </summary>
	[Fact]
	public void For_RegistersTheLogAndTheCatalogOnly()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = FeatureLog.For(services);
		_ = FeatureLog.For(services);

		// Assert
		Assert.Equal([typeof(FeatureLog), typeof(FeatureCatalog)], services.Select(static descriptor => descriptor.ServiceType));
	}

	/// <summary>
	/// Verifies that looking for the log for writing registers the validator of the options, the check on start and the hook that logs the catalog, once however often it is looked for.
	/// </summary>
	[Fact]
	public void ForWriting_RegistersTheValidatorTheStartCheckAndTheHook_OnceHoweverOftenItIsCalled()
	{
		// Arrange
		ServiceCollection services = new();
		FeatureLog first = FeatureLog.For(services);

		// Act
		FeatureLog second = FeatureLog.ForWriting(services);
		FeatureLog third = FeatureLog.ForWriting(services);

		// Assert
		Assert.Same(first, second);
		Assert.Same(first, third);
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureValidationOptions>));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<FeatureStartupOptions>));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && descriptor.ImplementationType == typeof(FeatureValidator));
	}

	/// <summary>
	/// Verifies that every credential domain of one collection writes to one log, whichever builder records.
	/// </summary>
	[Fact]
	public void Record_FromTheDefaultBuilderAndAKeyedBuilder_GoesToOneLog()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder defaultBuilder = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder keyed = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Act
		_ = defaultBuilder.UseAcmeProtocol("ssh");
		_ = keyed.UseAcmeProtocol("telnet");

		// Assert
		Assert.Equal(
			[("ssh", (string?)null), ("telnet", "lab")],
			FeatureLog.For(services).History.Select(static record => (record.Key, record.Domain)));
	}

	/// <summary>
	/// Verifies that two collections have two logs.
	/// </summary>
	[Fact]
	public void For_OnTwoCollections_ReturnsTwoLogs()
	{
		// Arrange
		ServiceCollection first = new();
		ServiceCollection second = new();

		// Act
		_ = first.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();

		// Assert
		Assert.Single(FeatureLog.For(first).History);
		Assert.Empty(FeatureLog.For(second).History);
	}

	/// <summary>
	/// Verifies the arguments of the lookup.
	/// </summary>
	[Fact]
	public void FindAndFor_WithNull_Throw()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureLog.Find(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureLog.For(null!));
	}

	/// <summary>
	/// Verifies that the log hands out snapshots: a list read earlier does not change when a record is added later.
	/// </summary>
	[Fact]
	public void History_IsASnapshot_ThatLaterRecordsDoNotChange()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		IReadOnlyList<FeatureRecord> before = FeatureLog.For(services).History;

		// Act
		_ = builder.UseAcmeProtocol("ssh");

		// Assert
		Assert.Single(before);
		Assert.Equal(2, FeatureLog.For(services).History.Count);
	}

	#endregion

	#region A record from a verb written outside NetTiller

	/// <summary>
	/// Verifies that a verb written in this test assembly, the way a package outside NetTiller writes one, records the seam, the key, the action, the scope, the domain and the owner it passed.
	/// </summary>
	[Fact]
	public void RecordFeature_FromAThirdPartyStyleVerb_RecordsEveryField()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		INetTillerBuilder returned = builder.UseAcmeLeases();

		// Assert
		Assert.Same(builder, returned);
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, AcmeFeatureVerbs.LEASES_KEY, FeatureAction.Selected, FeatureScope.Container, null, AcmeFeatureVerbs.OWNER), record);
	}

	/// <summary>
	/// Verifies that the owner constant a verb passes is the full name of the assembly that declares the verb: the check that keeps the source of a package free of reflection.
	/// </summary>
	[Fact]
	public void TheOwnerConstant_OfAVerbAssembly_IsTheNameOfThatAssembly()
	{
		// Act
		string? assemblyName = typeof(AcmeFeatureVerbs).Assembly.GetName().Name;

		// Assert
		Assert.Equal(AcmeFeatureVerbs.OWNER, assemblyName);
	}

	/// <summary>
	/// Verifies that the scope is a property of the record, so that one scope builder can hold verbs of both scopes.
	/// </summary>
	[Fact]
	public void RecordFeature_RecordsTheScopeOfEachRecord()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases().UseAcmeProtocol("ssh");

		// Assert
		Assert.Equal(
			[FeatureScope.Container, FeatureScope.Domain],
			FeatureLog.For(services).History.Select(static record => record.Scope));
	}

	/// <summary>
	/// Verifies that the domain of a record is the service key of the builder that recorded it, and null for the default builder.
	/// </summary>
	[Fact]
	public void RecordFeature_RecordsTheCredentialDomainOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseAcmeLeases();

		// Assert
		Assert.Equal([null, "lab"], FeatureLog.For(services).History.Select(static record => record.Domain));
	}

	/// <summary>
	/// Verifies that records are kept in the order they were made and are not merged: the history is a log.
	/// </summary>
	[Fact]
	public void RecordFeature_RepeatedRecords_AreAllKeptInCallOrder()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeProtocol("ssh").UseAcmeProtocol("telnet").UseAcmeProtocol("ssh");

		// Assert
		Assert.Equal(["ssh", "telnet", "ssh"], FeatureLog.For(services).History.Select(static record => record.Key));
	}

	/// <summary>
	/// Verifies that a scope builder is a builder of the family too: a verb written on a scope interface records through the same helper and gets the scope type back.
	/// </summary>
	[Fact]
	public void RecordFeature_OnAScopeBuilder_RecordsAndReturnsTheScopeType()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		IConfigRulesBuilder? scope = null;

		// Act
		_ = root.ConfigureConfigRules(rules => scope = rules.AddAcmeRule());

		// Assert
		Assert.NotNull(scope);
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal((FeatureSeams.CONFIG_RULE, "lab"), (record.Seam, record.Domain));
	}

	/// <summary>
	/// Verifies that the helper works for any builder of the family, not only the ones NetTiller builds, and returns the type it was given.
	/// </summary>
	[Fact]
	public void RecordFeature_OnAnyFeatureBuilder_ReturnsTheSameInstanceOfTheSameType()
	{
		// Arrange
		ServiceCollection services = new();
		OtherBuilder builder = new(services, "other");

		// Act
		OtherBuilder returned = builder.RecordFeature("contoso-widgets", "widget", FeatureAction.Added, FeatureScope.Domain, "Contoso.NetTiller.Widgets");

		// Assert
		Assert.Same(builder, returned);
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(new FeatureRecord("contoso-widgets", "widget", FeatureAction.Added, FeatureScope.Domain, "other", "Contoso.NetTiller.Widgets"), record);
	}

	#endregion

	#region Findings

	/// <summary>
	/// Verifies that a finding is kept with its severity, its fixed text, its owner and the domain of the builder, apart from the records.
	/// </summary>
	[Fact]
	public void RecordFinding_KeepsTheFindingApartFromTheRecords()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Act
		INetTillerBuilder returned = builder.RecordFinding(FeatureSeams.LEASE_COORDINATOR, "acme-leases", FeatureSeverity.Problem, "Fixed text.", AcmeFeatureVerbs.OWNER);

		// Assert
		Assert.Same(builder, returned);
		FeatureLog log = FeatureLog.For(services);
		Assert.Empty(log.History);
		FeatureFinding finding = Assert.Single(log.Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.LEASE_COORDINATOR, "acme-leases", "lab", FeatureSeverity.Problem, "Fixed text.", AcmeFeatureVerbs.OWNER), finding);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a missing builder is refused.
	/// </summary>
	[Fact]
	public void RecordFeatureAndFinding_WithANullBuilder_Throw()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => ((INetTillerBuilder)null!).RecordFeature("seam", "key", FeatureAction.Added, FeatureScope.Domain, "owner"));
		_ = Assert.Throws<ArgumentNullException>(static () => ((INetTillerBuilder)null!).RecordFinding("seam", "key", FeatureSeverity.Information, "text", "owner"));
	}

	/// <summary>
	/// Verifies that a seam, a key or an owner outside the name grammar is refused with fixed text that does not repeat the value, and that nothing is recorded.
	/// </summary>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="owner">The owner.</param>
	/// <param name="parameter">The parameter that is wrong.</param>
	[Theory]
	[InlineData("bad seam!", "key", "owner", "seam")]
	[InlineData("seam", "bad key!", "owner", "key")]
	[InlineData("seam", "key", "bad owner!", "owner")]
	[InlineData("", "key", "owner", "seam")]
	[InlineData("seam", " ", "owner", "key")]
	public void RecordFeatureAndFinding_WithANameOutsideTheGrammar_ThrowFixedTextAndRecordNothing(string seam, string key, string owner, string parameter)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException feature = Assert.Throws<ArgumentException>(() => builder.RecordFeature(seam, key, FeatureAction.Added, FeatureScope.Domain, owner));
		ArgumentException finding = Assert.Throws<ArgumentException>(() => builder.RecordFinding(seam, key, FeatureSeverity.Information, "text", owner));

		// Assert
		Assert.All([feature, finding], failure =>
		{
			Assert.Equal(parameter, failure.ParamName);
			Assert.DoesNotContain("bad", failure.Message, StringComparison.Ordinal);
		});
		FeatureLog? log = FeatureLog.Find(services);
		Assert.True(log is null || (log.History.Count == 0 && log.Findings.Count == 0));
	}

	/// <summary>
	/// Verifies that a missing seam, key or owner is a null argument.
	/// </summary>
	[Fact]
	public void RecordFeature_WithNullNames_ThrowNullArguments()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.RecordFeature(null!, "key", FeatureAction.Added, FeatureScope.Domain, "owner"));
		_ = Assert.Throws<ArgumentNullException>(() => builder.RecordFeature("seam", null!, FeatureAction.Added, FeatureScope.Domain, "owner"));
		_ = Assert.Throws<ArgumentNullException>(() => builder.RecordFeature("seam", "key", FeatureAction.Added, FeatureScope.Domain, null!));
	}

	/// <summary>
	/// Verifies that a value that is not a member of an enumeration is refused.
	/// </summary>
	[Fact]
	public void RecordFeatureAndFinding_WithAnUndefinedEnumerationValue_Throw()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		ArgumentOutOfRangeException action = Assert.Throws<ArgumentOutOfRangeException>(() => builder.RecordFeature("seam", "key", (FeatureAction)99, FeatureScope.Domain, "owner"));
		ArgumentOutOfRangeException scope = Assert.Throws<ArgumentOutOfRangeException>(() => builder.RecordFeature("seam", "key", FeatureAction.Added, (FeatureScope)99, "owner"));
		ArgumentOutOfRangeException severity = Assert.Throws<ArgumentOutOfRangeException>(() => builder.RecordFinding("seam", "key", (FeatureSeverity)99, "text", "owner"));
		Assert.Equal(["action", "scope", "severity"], [action.ParamName, scope.ParamName, severity.ParamName]);
	}

	/// <summary>
	/// Verifies that the text of a finding must not be blank.
	/// </summary>
	[Fact]
	public void RecordFinding_WithABlankText_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.RecordFinding("seam", "key", FeatureSeverity.Information, null!, "owner"));
		_ = Assert.Throws<ArgumentException>(() => builder.RecordFinding("seam", "key", FeatureSeverity.Information, " ", "owner"));
	}

	#endregion

	#region Items a selection takes the place of

	/// <summary>
	/// Verifies what a selection takes the place of when the container holds the keys <c>a</c> and then <c>c</c>: on an unknown seam and on a seam that holds many items, only the item itself; on an exclusive seam, the
	/// item in force (the later key took the place of the earlier one); on an exclusive-per-key seam in the container, only the item of the same key.
	/// </summary>
	/// <param name="seam">The seam of the selection.</param>
	/// <param name="selectedKey">The key that is about to be selected.</param>
	/// <param name="expected">The keys that the selection takes the place of, comma separated, in the order they were put in force.</param>
	[Theory]
	[InlineData("no-such-seam", "a", "a")]
	[InlineData(FeatureSeams.GOVERNANCE, "a", "a")]
	[InlineData(FeatureSeams.GOVERNANCE, "b", "")]
	[InlineData(FeatureSeams.LEASE_COORDINATOR, "b", "c")]
	[InlineData(FeatureSeams.SESSION_PROTOCOL, "a", "a")]
	[InlineData(FeatureSeams.SESSION_PROTOCOL, "b", "")]
	public void Superseded_OnContainerItems_ReturnsWhatTheSeamKindReplaces(string seam, string selectedKey, string expected)
	{
		// Arrange
		FeatureLog log = FeatureLog.For(new ServiceCollection());
		log.Add(new FeatureRecord(seam, "a", FeatureAction.Selected, FeatureScope.Container, null, "owner"));
		log.Add(new FeatureRecord(seam, "c", FeatureAction.Selected, FeatureScope.Container, null, "owner"));
		FeatureRecord selection = new(seam, selectedKey, FeatureAction.Selected, FeatureScope.Container, null, "owner");

		// Act
		IReadOnlyList<FeatureRecord> superseded = log.Superseded(selection);

		// Assert
		Assert.Equal(expected, string.Join(',', superseded.Select(static record => record.Key)));
	}

	/// <summary>
	/// Verifies that on an exclusive-per-key seam a selection in a credential domain takes the place of the item in force in that domain only.
	/// </summary>
	[Fact]
	public void Superseded_OnAnExclusivePerKeySeamInADomain_ReturnsTheItemOfThatDomainOnly()
	{
		// Arrange
		FeatureLog log = FeatureLog.For(new ServiceCollection());
		log.Add(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, "ssh", FeatureAction.Selected, FeatureScope.Domain, "lab", "owner"));
		log.Add(new FeatureRecord(FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureAction.Selected, FeatureScope.Domain, "edge", "owner"));
		FeatureRecord selection = new(FeatureSeams.SESSION_PROTOCOL, "telnet", FeatureAction.Selected, FeatureScope.Domain, "lab", "owner");

		// Act
		IReadOnlyList<FeatureRecord> superseded = log.Superseded(selection);

		// Assert
		Assert.Equal(["ssh"], superseded.Select(static record => record.Key));
	}

	#endregion

	/// <summary>A builder that NetTiller did not build: any package can implement the base of the family.</summary>
	private sealed class OtherBuilder(IServiceCollection services, string? name) : IFeatureBuilder
	{
		public IServiceCollection Services => services;

		public string? Name => name;
	}
}
