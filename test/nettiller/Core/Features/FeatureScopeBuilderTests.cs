// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

using System.Reflection;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the builder family: <see cref="IFeatureBuilder"/> as the base of the root builder and of the scope builders, and the openers that run a callback against a scope builder.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureScopeBuilderTests
{
	private const string GOVERNANCE = "governance";

	private const string CONFIG_RULES = "config-rules";

	private const string STATE = "state";

	private const string OBSERVABILITY = "observability";

	private const string CAPABILITIES = "capabilities";

	private const string DECORATORS = "decorators";

	/// <summary>Gets the areas that have an opener with a scope builder behind it.</summary>
	/// <returns>One row for each opener.</returns>
	public static TheoryData<string> Areas() => [GOVERNANCE, CONFIG_RULES, STATE, OBSERVABILITY, CAPABILITIES, DECORATORS];

	/// <summary>Runs the opener of an area with a callback that sees the scope builder as a member of the family, then adds one item through a verb written on the scope interface.</summary>
	private static INetTillerBuilder Open(INetTillerBuilder root, string area, Action<IFeatureBuilder> inspect) => area switch
	{
		GOVERNANCE => root.ConfigureGovernance(scope => { inspect(scope); _ = scope.AddAcmeGovernance(); }),
		CONFIG_RULES => root.ConfigureConfigRules(scope => { inspect(scope); _ = scope.AddAcmeRule(); }),
		STATE => root.ConfigureState(scope => { inspect(scope); _ = scope.AddAcmeState(); }),
		OBSERVABILITY => root.ConfigureObservability(scope => { inspect(scope); _ = scope.AddAcmeSink(); }),
		CAPABILITIES => root.ConfigureCapabilities(scope => { inspect(scope); _ = scope.AddAcmeCapability(); }),
		DECORATORS => root.ConfigureDecorators(scope => { inspect(scope); _ = scope.AddAcmeDecorator(); }),
		_ => throw new ArgumentOutOfRangeException(nameof(area)),
	};

	private static INetTillerBuilder OpenEmpty(INetTillerBuilder root, string area) => area switch
	{
		GOVERNANCE => root.ConfigureGovernance(static _ => { }),
		CONFIG_RULES => root.ConfigureConfigRules(static _ => { }),
		STATE => root.ConfigureState(static _ => { }),
		OBSERVABILITY => root.ConfigureObservability(static _ => { }),
		CAPABILITIES => root.ConfigureCapabilities(static _ => { }),
		DECORATORS => root.ConfigureDecorators(static _ => { }),
		_ => throw new ArgumentOutOfRangeException(nameof(area)),
	};

	private static INetTillerBuilder OpenThatThrows(INetTillerBuilder root, string area, Exception failure) => area switch
	{
		GOVERNANCE => root.ConfigureGovernance(scope => { _ = scope.AddAcmeGovernance(); throw failure; }),
		CONFIG_RULES => root.ConfigureConfigRules(scope => { _ = scope.AddAcmeRule(); throw failure; }),
		STATE => root.ConfigureState(scope => { _ = scope.AddAcmeState(); throw failure; }),
		OBSERVABILITY => root.ConfigureObservability(scope => { _ = scope.AddAcmeSink(); throw failure; }),
		CAPABILITIES => root.ConfigureCapabilities(scope => { _ = scope.AddAcmeCapability(); throw failure; }),
		DECORATORS => root.ConfigureDecorators(scope => { _ = scope.AddAcmeDecorator(); throw failure; }),
		_ => throw new ArgumentOutOfRangeException(nameof(area)),
	};

	#region The family

	/// <summary>
	/// Verifies that the drivers scope derives from the base of the family and declares the four primitives of the drivers, each taking the owner first and returning the scope; every other verb of the drivers is an extension method.
	/// </summary>
	[Fact]
	public void TheDriversScope_DerivesFromTheBase_AndDeclaresTheFourPrimitives()
	{
		// Arrange
		MethodInfo[] declared = [.. typeof(IDriversBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)];

		// Assert
		Assert.True(typeof(IFeatureBuilder).IsAssignableFrom(typeof(IDriversBuilder)));
		Assert.Empty(typeof(IDriversBuilder).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));
		Assert.Equal(["Add", "Remove", "RemoveGroup", "Update"], declared.Select(static method => method.Name).Order(StringComparer.Ordinal));
		Assert.All(declared, static method =>
		{
			Assert.Equal(typeof(IDriversBuilder), method.ReturnType);
			Assert.Equal("owner", method.GetParameters()[0].Name);
		});
	}

	/// <summary>
	/// Verifies that the root builder and every scope builder derive from the base of the family, and that none of them declares a verb or any member of its own beyond the two properties the root repeats: the verbs are
	/// extension methods. The drivers scope is the one exception, checked by its own test: it declares the four primitives that every verb of a driver is written with.
	/// </summary>
	[Fact]
	public void TheFamily_DerivesFromTheBase_AndDeclaresNoMembersOfItsOwn()
	{
		// Arrange
		Type[] members =
		[
			typeof(IGovernanceBuilder),
			typeof(IConfigRulesBuilder),
			typeof(IStateBuilder),
			typeof(IObservabilityBuilder),
			typeof(ICapabilitiesBuilder),
			typeof(IDecoratorsBuilder),
		];

		// Assert
		Assert.All(members, static member =>
		{
			Assert.True(member.IsInterface);
			Assert.True(typeof(IFeatureBuilder).IsAssignableFrom(member), member.Name);
			Assert.Empty(member.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly));
		});
		Assert.True(typeof(IFeatureBuilder).IsAssignableFrom(typeof(INetTillerBuilder)));
		Assert.Equal(["Name", "Services"], typeof(IFeatureBuilder).GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal));
		Assert.All(
			typeof(INetTillerBuilder).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly),
			static property => Assert.True(property.Name is "Name" or "Services", property.Name));
		Assert.DoesNotContain(typeof(INetTillerBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), static method => !method.IsSpecialName);
	}

	/// <summary>
	/// Verifies that the builder AddNetTiller returns is a feature builder with the service collection and the service key it was created with.
	/// </summary>
	[Fact]
	public void TheRootBuilder_IsAFeatureBuilder_WithTheServicesAndTheKey()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Assert
		IFeatureBuilder asBase = shared;
		Assert.Same(services, asBase.Services);
		Assert.Null(asBase.Name);
		Assert.Equal("lab", ((IFeatureBuilder)lab).Name);
	}

	/// <summary>
	/// Verifies that the root builder serves the two members it repeats and the members of the base of the family with one value, so that a verb on the root and a helper on the family never see different collections or keys.
	/// </summary>
	[Fact]
	public void TheRootBuilder_ServesTheRepeatedMembersAndTheBaseMembersWithOneValue()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");

		// Assert
		Assert.Same(((IFeatureBuilder)shared).Services, shared.Services);
		Assert.Equal(((IFeatureBuilder)shared).Name, shared.Name);
		Assert.Same(((IFeatureBuilder)lab).Services, lab.Services);
		Assert.Equal(((IFeatureBuilder)lab).Name, lab.Name);
	}

	/// <summary>
	/// Verifies that the drivers scope has an implementation like the other scopes: a member of the family over the service collection and the service key it was given, and a verb written on its interface records through the helper of the family.
	/// </summary>
	[Fact]
	public void TheDriversScope_HasAnImplementation_OverTheServicesAndTheKey()
	{
		// Arrange
		ServiceCollection services = new();
		DriversBuilder scope = new(services, "lab");

		// Act
		_ = scope.AddAcmeDriver();

		// Assert
		Assert.Same(services, scope.Services);
		Assert.Equal("lab", scope.Name);
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, AcmeFeatureVerbs.ITEM_KEY, FeatureAction.Added, FeatureScope.Container, "lab", AcmeFeatureVerbs.OWNER), record);
	}

	#endregion

	#region Openers

	/// <summary>
	/// Verifies that an opener runs its callback before it returns, with a scope builder that has the same service collection and the same service key as the builder it was opened on, and returns that builder.
	/// </summary>
	/// <param name="area">The area of the opener.</param>
	[Theory]
	[MemberData(nameof(Areas))]
	public void Configure_RunsTheCallbackEagerly_WithAScopeThatSharesTheServicesAndTheName(string area)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		IFeatureBuilder? seen = null;

		// Act
		INetTillerBuilder returned = Open(root, area, scope => seen = scope);

		// Assert
		Assert.Same(root, returned);
		Assert.NotNull(seen);
		Assert.NotSame(root, seen);
		Assert.Same(root.Services, seen.Services);
		Assert.Equal("lab", seen.Name);
	}

	/// <summary>
	/// Verifies that the scope builder of the default builder has no service key.
	/// </summary>
	/// <param name="area">The area of the opener.</param>
	[Theory]
	[MemberData(nameof(Areas))]
	public void Configure_OnTheDefaultBuilder_GivesAScopeWithoutAKey(string area)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords();
		bool ran = false;
		string? name = "not set";

		// Act
		_ = Open(root, area, scope =>
		{
			ran = true;
			name = scope.Name;
		});

		// Assert
		Assert.True(ran);
		Assert.Null(name);
	}

	/// <summary>
	/// Verifies that a verb written on a scope interface records through the helper of the family, and that the opener itself records nothing of its own.
	/// </summary>
	/// <param name="area">The area of the opener.</param>
	[Theory]
	[MemberData(nameof(Areas))]
	public void Configure_AVerbOnTheScopeInterface_RecordsThroughRecordFeature(string area)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = Open(root, area, static _ => { });

		// Assert
		FeatureRecord record = Assert.Single(FeatureLog.For(services).History);
		Assert.Equal((FeatureAction.Added, AcmeFeatureVerbs.OWNER, AcmeFeatureVerbs.ITEM_KEY), (record.Action, record.Owner, record.Key));
		Assert.NotNull(FeatureSeams.KindOf(record.Seam));
	}

	/// <summary>
	/// Verifies that an opener called with an empty callback leaves the feature log as it was.
	/// </summary>
	/// <param name="area">The area of the opener.</param>
	[Theory]
	[MemberData(nameof(Areas))]
	public void Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged(string area)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		IReadOnlyList<FeatureRecord> history = FeatureLog.For(services).History;
		IReadOnlyList<FeatureFinding> findings = FeatureLog.For(services).Findings;

		// Act
		_ = OpenEmpty(root, area);

		// Assert
		Assert.Equal(history, FeatureLog.For(services).History);
		Assert.Equal(findings, FeatureLog.For(services).Findings);
	}

	/// <summary>
	/// Verifies that an exception from the callback reaches the caller unchanged and that what the callback recorded before it stays: there is no rollback.
	/// </summary>
	/// <param name="area">The area of the opener.</param>
	[Theory]
	[MemberData(nameof(Areas))]
	public void Configure_WhenTheCallbackThrows_PropagatesTheExceptionWithoutRollback(string area)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords();
		InvalidOperationException failure = new("The callback failed.");

		// Act
		InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => OpenThatThrows(root, area, failure));

		// Assert
		Assert.Same(failure, thrown);
		_ = Assert.Single(FeatureLog.For(services).History);
	}

	/// <summary>
	/// Verifies that the openers refuse a missing builder and a missing callback.
	/// </summary>
	[Fact]
	public void Configure_WithNulls_Throws()
	{
		// Arrange
		INetTillerBuilder root = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureGovernance(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureConfigRules(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureState(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureObservability(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureCapabilities(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureScopeExtensions.ConfigureDecorators(null!, static _ => { }));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureGovernance(null!));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureConfigRules(null!));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureState(null!));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureObservability(null!));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureCapabilities(null!));
		_ = Assert.Throws<ArgumentNullException>(() => root.ConfigureDecorators(null!));
	}

	/// <summary>
	/// Verifies that the openers chain: each returns the root builder, so a host opens several scopes in one expression.
	/// </summary>
	[Fact]
	public void Configure_Chains_AcrossAreas()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder root = services.AddNetTillerWithoutDefaultRecords();

		// Act
		INetTillerBuilder returned = root
			.ConfigureGovernance(static scope => scope.AddAcmeGovernance())
			.ConfigureConfigRules(static scope => scope.AddAcmeRule())
			.ConfigureState(static scope => scope.AddAcmeState());

		// Assert
		Assert.Same(root, returned);
		Assert.Equal(
			[FeatureSeams.GOVERNANCE, FeatureSeams.CONFIG_RULE, FeatureSeams.STATE_SOURCE],
			FeatureLog.For(services).History.Select(static record => record.Seam));
	}

	#endregion
}
