// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// Tests of the work that a package outside NetTiller contributes to an engine with the public <see cref="Contributions.TryRegister"/>: the Acme names follow the name policy, are registered once, take the key of their credential domain
/// the way the engine does, and clash with another package that claims the same pack or the same operation, naming both packages.
/// </summary>
/// <remarks>
/// The project references NetTiller.Core only and the core grants it no internals, so everything here is written with the public surface: the three types of the contribution are public, and the verb of the package compiles against them
/// as a third-party verb does.
/// </remarks>
public sealed class AcmeContributionTests
{
	private const string OTHER_OWNER = "Contoso.NetTiller.Beta";

	private const string LAB = "lab";

	private static string[] Names(string? serviceKey) =>
	[
		ContributedNames.FinalName(serviceKey, AcmeContributions.ECHO_STEP),
		ContributedNames.FinalName(serviceKey, AcmeContributions.AUDIT_STEP),
	];

	/// <summary>
	/// Verifies that the three types that a package needs to contribute are public types of the core, which is what lets this project, which has no access to the internals of the core, compile its verbs.
	/// </summary>
	[Fact]
	public void TheTypesOfTheContribution_ArePublic_ForAPackageWithoutInternals()
	{
		// Arrange
		Type[] types = [typeof(ContributedNames), typeof(Contributions), typeof(ContributionKind)];

		// Act and Assert
		Assert.All(types, static type => Assert.True(type.IsVisible));
	}

	/// <summary>
	/// Verifies that each name of the package, its pack and its owner meet the name policy, so that the registration of the package is accepted at start-up.
	/// </summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData(AcmeContributions.ECHO_STEP)]
	[InlineData(AcmeContributions.AUDIT_STEP)]
	[InlineData(AcmeContributions.REPORT_WORKFLOW)]
	public void TheAcmeNames_MeetTheNamePolicy(string name)
	{
		// Act
		IReadOnlyList<string> problems = ContributedNames.Validate(AcmeContributions.PACK, name, AcmeContributions.VERSION);

		// Assert
		Assert.Empty(problems);
		Assert.False(ContributedNames.IsReservedPack(AcmeContributions.PACK));
		Assert.True(FeatureNames.IsValidName(AcmeVerbs.OWNER));
	}

	/// <summary>
	/// Verifies that the Acme steps are registered through the ledger once: the first call registers both names with the engine, and a second call for the same engine registers nothing and does not call the engine again.
	/// </summary>
	[Fact]
	public void AddAcmeSteps_RegistersOnce_ForOneEngine()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();

		// Act
		bool first = services.AddAcmeSteps(engine);
		bool second = services.AddAcmeSteps(engine);

		// Assert
		Assert.True(first);
		Assert.False(second);
		Assert.Equal(Names(serviceKey: null), engine.Registered);
	}

	/// <summary>
	/// Verifies that a credential domain with a key registers the steps under the key and a slash, as the engine does, and that the same package registers again for another key, and for another engine.
	/// </summary>
	[Fact]
	public void AddAcmeSteps_ForAKeyedDomain_RegistersTheNamesUnderTheKey_AndAgainForAnotherKeyAndEngine()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();
		AcmeContributions.AcmeEngine otherEngine = new();

		// Act
		bool unkeyed = services.AddAcmeSteps(engine);
		bool keyed = services.AddAcmeSteps(engine, LAB);
		bool keyedAgain = services.AddAcmeSteps(engine, LAB);
		bool otherWorker = services.AddAcmeSteps(otherEngine, LAB);

		// Assert
		Assert.True(unkeyed);
		Assert.True(keyed);
		Assert.False(keyedAgain);
		Assert.True(otherWorker);
		Assert.Equal([.. Names(serviceKey: null), .. Names(LAB)], engine.Registered);
		Assert.Equal(["lab/Acme/Echo", "lab/Acme/Audit/Write"], otherEngine.Registered);
	}

	/// <summary>
	/// Verifies that the operations that the steps are metered under are derived from the names, and are the same for every key of the domain.
	/// </summary>
	[Fact]
	public void TheOperationsOfTheAcmeSteps_AreDerivedFromTheNames()
	{
		// Act
		string echo = ContributedNames.OperationFor(AcmeContributions.ECHO_STEP);
		string audit = ContributedNames.OperationFor(AcmeContributions.AUDIT_STEP);

		// Assert
		Assert.Equal("acme.echo", echo);
		Assert.Equal("acme.audit.write", audit);
	}

	/// <summary>
	/// Verifies that the workflow of the package is registered once, without a key, next to its steps on the same engine.
	/// </summary>
	[Fact]
	public void AddAcmeWorkflows_RegistersOnce_NextToTheSteps()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();

		// Act
		bool steps = services.AddAcmeSteps(engine, LAB);
		bool first = services.AddAcmeWorkflows(engine);
		bool second = services.AddAcmeWorkflows(engine);

		// Assert
		Assert.True(steps);
		Assert.True(first);
		Assert.False(second);
		Assert.Equal([.. Names(LAB), AcmeContributions.REPORT_WORKFLOW], engine.Registered);
	}

	/// <summary>
	/// Verifies that a registration adds nothing to the service collection: the ledgers are kept by the core for the collection and are not a service of it, so a host that lists its registrations sees only its own.
	/// </summary>
	[Fact]
	public void TheRegistration_AddsNothingToTheServiceCollection()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		int before = services.Count;

		// Act
		bool registered = services.AddAcmeSteps(new AcmeContributions.AcmeEngine());

		// Assert
		Assert.True(registered);
		Assert.Equal(before, services.Count);
	}

	/// <summary>
	/// Verifies that another package cannot register the pack of Acme: the registration is refused at start-up with a message that names the pack and both packages, and Acme itself is not affected.
	/// </summary>
	[Fact]
	public void ASecondPackage_ThatClaimsThePackOfAcme_IsRefused_NamingBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();
		_ = services.AddAcmeSteps(engine);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(
			services,
			engine,
			ContributionKind.Step,
			AcmeContributions.PACK,
			OTHER_OWNER,
			credentialDomain: null,
			typeof(AcmeContributions.IAcmeSteps),
			[("Acme/Other", AcmeContributions.VERSION)],
			static () => { }));

		// Assert
		Assert.Equal($"The pack 'Acme' is registered by the package '{AcmeVerbs.OWNER}' and cannot also be registered by the package '{OTHER_OWNER}'.", exception.Message);
	}

	/// <summary>
	/// Verifies that another package whose name derives the operation of an Acme step is refused with a message that names both names, the operation and both packages.
	/// </summary>
	[Fact]
	public void ASecondPackage_WhoseNameDerivesTheOperationOfAnAcmeStep_IsRefused_NamingBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();
		_ = services.AddAcmeSteps(engine);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(
			services,
			new object(),
			ContributionKind.Step,
			"acme",
			OTHER_OWNER,
			credentialDomain: null,
			typeof(AcmeContributions.IAcmeSteps),
			[("acme/Echo", AcmeContributions.VERSION)],
			static () => { }));

		// Assert
		Assert.Equal(
			$"The names 'Acme/Echo' and 'acme/Echo' map to the same telemetry operation 'acme.echo', contributed by the package '{AcmeVerbs.OWNER}' and by the package '{OTHER_OWNER}'. Rename one of them.",
			exception.Message);
	}

	/// <summary>
	/// Verifies that another package whose pack and key reproduce a final name of Acme is refused with a message that names the final name and both packages, so that the duplicate is found at registration and not when the engine is built.
	/// </summary>
	[Fact]
	public void ASecondPackage_WhoseKeyedNameIsAFinalNameOfAcme_IsRefused_NamingBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		AcmeContributions.AcmeEngine engine = new();
		_ = services.AddAcmeSteps(engine, LAB);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Contributions.TryRegister(
			services,
			engine,
			ContributionKind.Step,
			LAB,
			OTHER_OWNER,
			credentialDomain: null,
			typeof(AcmeContributions.IAcmeSteps),
			[("lab/Acme/Echo", AcmeContributions.VERSION)],
			static () => { }));

		// Assert
		Assert.Equal(
			$"The step 'lab/Acme/Echo' (version 'V1') is contributed twice: by the package '{AcmeVerbs.OWNER}' and by the package '{OTHER_OWNER}'. Rename one of them, or register only one.",
			exception.Message);
	}

	/// <summary>
	/// Verifies that a package that takes a name that first-party work reserves is refused before it reaches the engine.
	/// </summary>
	[Fact]
	public void APackage_ThatTakesAReservedPack_IsRefused()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Contributions.TryRegister(
			services,
			new object(),
			ContributionKind.Step,
			"NetTiller",
			AcmeVerbs.OWNER,
			credentialDomain: null,
			typeof(AcmeContributions.IAcmeSteps),
			[("NetTiller/Echo", AcmeContributions.VERSION)],
			static () => { }));

		// Assert
		Assert.Equal("pack", exception.ParamName);
	}
}
