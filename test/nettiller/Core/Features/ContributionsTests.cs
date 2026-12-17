// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="Contributions.TryRegister"/>, the one registration of the work that a package contributes to an engine: what it refuses, what it records, and that it does both atomically. Each policy rule that the registration
/// applies (the owner, the pack, the credential domain key) has an accepted vector and a refused vector, and the three ledgers (the name of each catalog, the operation of each collection, the owner of each pack) each have vectors that
/// show where they apply and where they do not.
/// </summary>
/// <remarks>
/// <para>
/// A refusal records nothing: after every refused call the tests register again what the refused call named, and the registration succeeds. The messages are pinned in full, since they are fixed text that holds only values that
/// passed their own grammar.
/// </para>
/// <para>
/// The scope is any object, as it is for an engine: a builder of the workflow engine stands for a worker, so two scopes in one collection are two workers.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ContributionsTests
{
	private const string OWNER_A = "Contoso.NetTiller.Alpha";

	private const string OWNER_B = "Contoso.NetTiller.Beta";

	private const string OWNER_C = "Contoso.NetTiller.Gamma";

	private const string PACK = "Acme";

	private const string ECHO = "Acme/Echo";

	private const string V1 = "V1";

	private const string V2 = "V2";

	private const string LAB = "lab";

	private const string REENTRY = "A registration cannot start another contribution while it runs; register before it or after it.";

	private const string NO_NAMES = "A contribution must name at least one name and version.";

	private const string MISSING_VALUE = "Every entry of the names must hold a name and a version.";

	private const string DOMAIN_KEY = "The credential domain key of a contributed registration must not be blank, must not contain '/', and must not be a name that first-party steps, activities and workflows reserve.";

	private static readonly Action _noOp = static () => { };

	private static string Clash(string kind, string name, string version, string first, string second) =>
		$"The {kind} '{name}' (version '{version}') is contributed twice: by the package '{first}' and by the package '{second}'. Rename one of them, or register only one.";

	private static string OperationClash(string first, string second, string operation, string firstOwner, string secondOwner) =>
		$"The names '{first}' and '{second}' map to the same telemetry operation '{operation}', contributed by the package '{firstOwner}' and by the package '{secondOwner}'. Rename one of them.";

	private static string PackOwner(string pack, string first, string second) =>
		$"The pack '{pack}' is registered by the package '{first}' and cannot also be registered by the package '{second}'.";

	private static bool Register(
		IServiceCollection services,
		object scope,
		ContributionKind kind,
		string pack,
		string owner,
		string? domain,
		Type contract,
		(string Name, string Version)[] names,
		Action? register = null) =>
		Contributions.TryRegister(services, scope, kind, pack, owner, domain, contract, names, register ?? _noOp);

	// The engine call of a concurrency test: it holds the lock of the collection for a moment, so that a registration that checks the ledgers and records in two steps shows itself to the other callers.
	private static void Widen() => Thread.Sleep(1);

	private static bool Step(IServiceCollection services, object scope, string pack, string owner, Type contract, (string Name, string Version)[] names, string? domain = null, Action? register = null) =>
		Register(services, scope, ContributionKind.Step, pack, owner, domain, contract, names, register);

	private static bool Acme(IServiceCollection services, object scope, string? domain = null) =>
		Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], domain);

	/// <summary>
	/// Verifies that the first call of a key registers, runs the engine call once and returns <see langword="true"/>, and that the call writes nothing to the service collection, which only keys the ledger.
	/// </summary>
	[Fact]
	public void TryRegister_OnTheFirstCall_RunsTheEngineCallOnce_AndAddsNothingToTheCollection()
	{
		// Arrange
		ServiceCollection services = new();
		int calls = 0;

		// Act
		bool registered = Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.True(registered);
		Assert.Equal(1, calls);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a repeated key returns <see langword="false"/> and does not run the engine call again, whatever number of times it is repeated.
	/// </summary>
	[Fact]
	public void TryRegister_OnARepeatedKey_ReturnsFalse_AndDoesNotRunTheEngineCallAgain()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		bool first = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);
		bool second = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);
		bool third = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.True(first);
		Assert.False(second);
		Assert.False(third);
		Assert.Equal(1, calls);
	}

	/// <summary>
	/// Verifies that the key covers the contract and not the names: the same scope, kind, pack, domain and contract is a repeat whatever names it carries.
	/// </summary>
	[Fact]
	public void TryRegister_OnTheSameContract_WithOtherNames_IsARepeat()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;
		_ = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Act
		bool repeated = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [("Acme/Other", V1)], register: () => calls++);
		bool otherNameFree = Step(services, scope, PACK, OWNER_A, typeof(IBetaSteps), [("Acme/Other", V1)], register: () => calls++);

		// Assert
		Assert.False(repeated);
		Assert.True(otherNameFree);
		Assert.Equal(2, calls);
	}

	/// <summary>
	/// Verifies that each part of the key makes another registration: the scope (a second worker), the kind, and the credential domain, with the same pack, owner, contract and names.
	/// </summary>
	[Fact]
	public void TryRegister_WithAnotherScopeKindOrDomain_IsAnotherRegistration()
	{
		// Arrange
		ServiceCollection services = new();
		object workerOne = new();
		object workerTwo = new();
		_ = Acme(services, workerOne);

		// Act
		bool otherScope = Acme(services, workerTwo);
		bool otherKind = Register(services, workerOne, ContributionKind.Workflow, PACK, OWNER_A, null, typeof(IAlphaSteps), [(ECHO, V1)]);
		bool otherDomain = Acme(services, workerOne, LAB);
		bool againOtherDomain = Acme(services, workerOne, LAB);

		// Assert
		Assert.True(otherScope);
		Assert.True(otherKind);
		Assert.True(otherDomain);
		Assert.False(againOtherDomain);
	}

	/// <summary>
	/// Verifies that the scope is told apart by reference, as the engine tells its catalogs apart: two scopes that are equal but are not the same object are two workers.
	/// </summary>
	[Fact]
	public void TryRegister_TellsTheScopesApartByReference()
	{
		// Arrange
		ServiceCollection services = new();
		string workerOne = new('w', 3);
		string workerTwo = new('w', 3);

		// Act
		bool first = Acme(services, workerOne);
		bool second = Acme(services, workerTwo);
		bool repeated = Acme(services, workerOne);

		// Assert
		Assert.Equal(workerOne, workerTwo);
		Assert.True(first);
		Assert.True(second);
		Assert.False(repeated);
	}

	/// <summary>
	/// Verifies that the ledgers belong to the service collection: the same key in another collection is a first call.
	/// </summary>
	[Fact]
	public void TryRegister_KeepsOneLedgerForEachCollection()
	{
		// Arrange
		ServiceCollection one = new();
		ServiceCollection two = new();
		object scope = new();

		// Act
		bool inOne = Acme(one, scope);
		bool inTwo = Acme(two, scope);
		bool repeatedInOne = Acme(one, scope);

		// Assert
		Assert.True(inOne);
		Assert.True(inTwo);
		Assert.False(repeatedInOne);
	}

	/// <summary>
	/// Verifies the owner ledger, refused vector: a second owner for a pack is refused, whichever contract, scope or kind it registers, and the message names the pack and both owners.
	/// </summary>
	/// <param name="variant">What the second registration varies: the contract, the scope or the kind.</param>
	[Theory]
	[InlineData("contract")]
	[InlineData("scope")]
	[InlineData("kind")]
	public void TryRegister_OfASecondOwnerForAPack_ThrowsAndNamesThePackAndBothOwners(string variant)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Acme(services, scope);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Register(
			services,
			variant == "scope" ? new object() : scope,
			variant == "kind" ? ContributionKind.Workflow : ContributionKind.Step,
			PACK,
			OWNER_B,
			null,
			variant == "contract" ? typeof(IBetaSteps) : typeof(IAlphaSteps),
			[("Acme/Other", V1)]));

		// Assert
		Assert.Equal(PackOwner(PACK, OWNER_A, OWNER_B), exception.Message);
	}

	/// <summary>
	/// Verifies that a second owner is refused also for the key that the first owner registered, and does not get the quiet <see langword="false"/> of a repeat.
	/// </summary>
	[Fact]
	public void TryRegister_OfASecondOwnerOnTheSameKey_ThrowsAndIsNotARepeat()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Acme(services, scope);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]));

		// Assert
		Assert.Equal(PackOwner(PACK, OWNER_A, OWNER_B), exception.Message);
	}

	/// <summary>
	/// Verifies the owner ledger, accepted vectors: the owner of a pack registers it again in another scope and kind, and a second owner has the pack in another collection, and has another pack in this one.
	/// </summary>
	[Fact]
	public void TryRegister_OfThePackOfAnotherOwner_InAnotherCollectionOrWithAnotherPack_Registers()
	{
		// Arrange
		ServiceCollection one = new();
		ServiceCollection two = new();
		_ = Acme(one, new object());

		// Act
		bool sameOwner = Register(one, new object(), ContributionKind.Workflow, PACK, OWNER_A, null, typeof(IAlphaSteps), [("Acme/Flow", V1)]);
		bool otherCollection = Step(two, new object(), PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]);
		bool otherPack = Step(one, new object(), "Beta", OWNER_B, typeof(IAlphaSteps), [("Beta/Echo", V1)]);

		// Assert
		Assert.True(sameOwner);
		Assert.True(otherCollection);
		Assert.True(otherPack);
	}

	/// <summary>
	/// Verifies that the packs are told apart as they are written: a second owner can take a pack that only differs in case, the engine telling the two names apart.
	/// </summary>
	[Fact]
	public void TryRegister_OfAPackThatDiffersInCase_IsAnotherPack()
	{
		// Arrange
		ServiceCollection services = new();
		_ = Acme(services, new object());

		// Act
		bool registered = Register(services, new object(), ContributionKind.Workflow, "acme", OWNER_B, null, typeof(IBetaSteps), [("acme/Flow", V1)]);

		// Assert
		Assert.True(registered);
	}

	private interface IAlphaSteps;

	private interface IBetaSteps;

	private interface IGammaSteps;
}
