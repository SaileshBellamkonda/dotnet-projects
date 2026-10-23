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
public sealed class ContributionsTests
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
	/// Verifies that a missing argument is refused as a missing argument, and names it.
	/// </summary>
	/// <param name="parameter">The name of the parameter that is missing.</param>
	[Theory]
	[InlineData("services")]
	[InlineData("scope")]
	[InlineData("pack")]
	[InlineData("owner")]
	[InlineData("contract")]
	[InlineData("names")]
	[InlineData("register")]
	public void TryRegister_WithAMissingArgument_ThrowsArgumentNullException(string parameter)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => Contributions.TryRegister(
			parameter == "services" ? null! : services,
			parameter == "scope" ? null! : new object(),
			ContributionKind.Step,
			parameter == "pack" ? null! : PACK,
			parameter == "owner" ? null! : OWNER_A,
			credentialDomain: null,
			parameter == "contract" ? null! : typeof(IAlphaSteps),
			parameter == "names" ? null! : [(ECHO, V1)],
			parameter == "register" ? null! : _noOp));

		// Assert
		Assert.Equal(parameter, exception.ParamName);
	}

	/// <summary>
	/// Verifies that a kind that is not a member of the enumeration is refused, and that the refusal records nothing.
	/// </summary>
	[Fact]
	public void TryRegister_WithAKindThatIsNotAMember_ThrowsArgumentOutOfRangeException_AndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => Register(services, scope, (ContributionKind)42, PACK, OWNER_A, null, typeof(IAlphaSteps), [(ECHO, V1)]));
		bool afterwards = Acme(services, scope);

		// Assert
		Assert.Equal("kind", exception.ParamName);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies the owner rule, accepted vectors: the full name of an assembly, and a name of the longest length that the name grammar allows.
	/// </summary>
	/// <param name="owner">The owner.</param>
	[Theory]
	[InlineData("GoldBull.NetTiller.Acme.Tests")]
	[InlineData("a")]
	[InlineData("Contoso.NetTiller.Management.State.Workflow.Steps")]
	[InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
	public void TryRegister_WithAnOwnerOfTheNameGrammar_Registers(string owner)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		bool registered = Step(services, new object(), PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)]);

		// Assert
		Assert.True(registered);
	}

	/// <summary>
	/// Verifies the owner rule, refused vectors: an owner that is blank, has a space or a slash, or is longer than the name grammar allows is refused with the fixed text of the feature model, without the owner in it; the refusal records
	/// nothing, so the same call with a good owner registers.
	/// </summary>
	/// <param name="owner">The owner.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("bad owner forged")]
	[InlineData("Contoso/Alpha")]
	[InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
	public void TryRegister_WithAnOwnerOutsideTheNameGrammar_ThrowsArgumentException_AndRecordsNothing(string owner)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++));
		bool afterwards = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.Equal("owner", exception.ParamName);
		Assert.StartsWith("The owner of a feature must be 1 to 64 letters, digits, dots, hyphens or underscores.", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("forged", exception.Message, StringComparison.Ordinal);
		Assert.True(afterwards);
		Assert.Equal(1, calls);
	}

	/// <summary>
	/// Verifies the pack rule, refused vectors: a pack that is not letters and digits that start with a letter, and a pack that first-party work reserves, are refused with the text of the policy, before the engine is called.
	/// </summary>
	/// <param name="pack">The pack.</param>
	/// <param name="expected">The start of the message.</param>
	[Theory]
	[InlineData("Acme.Tests", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("1Acme", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("", "The pack must be letters and digits that start with a letter, at most 126 characters.")]
	[InlineData("NetTiller", "The pack 'NetTiller' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.")]
	[InlineData("itsm", "The pack 'itsm' is a name that first-party steps, activities and workflows reserve. Choose the pack name of the package.")]
	public void TryRegister_WithAPackThatBreaksThePolicy_ThrowsArgumentException_BeforeTheEngineIsCalled(string pack, string expected)
	{
		// Arrange
		ServiceCollection services = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, new object(), pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)], register: () => calls++));

		// Assert
		Assert.Equal("pack", exception.ParamName);
		Assert.StartsWith(expected, exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, calls);
	}

	/// <summary>
	/// Verifies the credential domain rule, accepted vectors: no key, and a key without a slash that is not reserved, for the step, which is registered under the key.
	/// </summary>
	/// <param name="domain">The key of the domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	[InlineData("prod-eu")]
	[InlineData("Nettillers")]
	public void TryRegister_WithAKeyWithoutASlash_Registers(string? domain)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		bool registered = Acme(services, new object(), domain);

		// Assert
		Assert.True(registered);
	}

	/// <summary>
	/// Verifies the credential domain rule, refused vectors: a key with a slash (a key a/b and a name b/c become the final name a/b/c, as the key a and the name b/b/c do), a blank key, and a reserved word in any case (the key NetTiller and the
	/// name Command/Send would give the final name of a first-party step) are refused with the one fixed text, before the engine is called, and the refusal records nothing.
	/// </summary>
	/// <param name="domain">The key of the domain.</param>
	[Theory]
	[InlineData("a/b")]
	[InlineData("/")]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("NetTiller")]
	[InlineData("nettiller")]
	[InlineData("ITSM")]
	[InlineData("dtfx")]
	public void TryRegister_WithAKeyThatBreaksThePolicy_ThrowsArgumentException_AndRecordsNothing(string domain)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], domain, () => calls++));
		bool afterwards = Acme(services, scope);

		// Assert
		Assert.Equal("credentialDomain", exception.ParamName);
		Assert.StartsWith(DOMAIN_KEY, exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, calls);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies that the key of the domain is checked for a workflow too, though a workflow is registered without it: the rule is a rule of the registration and not of the name.
	/// </summary>
	[Fact]
	public void TryRegister_OfAWorkflow_WithAKeyThatBreaksThePolicy_ThrowsArgumentException()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Register(services, new object(), ContributionKind.Workflow, PACK, OWNER_A, "a/b", typeof(IAlphaSteps), [("Acme/Flow", V1)]));

		// Assert
		Assert.Equal("credentialDomain", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a registration of no names is refused, and that an entry without a name or a version is refused.
	/// </summary>
	[Fact]
	public void TryRegister_WithNoNamesOrAnEmptyEntry_ThrowsArgumentException()
	{
		// Arrange
		ServiceCollection services = new();
		(string Name, string Version) hollow = default;
		(string Name, string Version) withoutVersion = (ECHO, null!);
		(string Name, string Version) withoutName = (null!, V1);

		// Act
		ArgumentException none = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), []));
		ArgumentException empty = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [hollow]));
		ArgumentException unversioned = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [withoutVersion]));
		ArgumentException unnamed = Assert.Throws<ArgumentException>(() => Step(services, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [withoutName]));

		// Assert
		Assert.Equal("names", none.ParamName);
		Assert.StartsWith(NO_NAMES, none.Message, StringComparison.Ordinal);
		Assert.Equal("names", empty.ParamName);
		Assert.StartsWith(MISSING_VALUE, empty.Message, StringComparison.Ordinal);
		Assert.Equal("names", unversioned.ParamName);
		Assert.StartsWith(MISSING_VALUE, unversioned.Message, StringComparison.Ordinal);
		Assert.Equal("names", unnamed.ParamName);
		Assert.StartsWith(MISSING_VALUE, unnamed.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a name that breaks the name policy is refused with the position of the name and the problems of the policy, before the engine is called, and that the names before it are not recorded either.
	/// </summary>
	[Fact]
	public void TryRegister_WithANameThatBreaksThePolicy_ThrowsArgumentException_AndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1), ("Acme/Bad", "v1")], register: () => calls++));
		bool afterwards = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => calls++);

		// Assert
		Assert.Equal("names", exception.ParamName);
		Assert.StartsWith("The name at position 1 of the list is refused. The version must be V followed by a whole number without a leading zero, for example 'V1'.", exception.Message, StringComparison.Ordinal);
		Assert.True(afterwards);
		Assert.Equal(1, calls);
	}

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
	/// Verifies the name ledger, refused vector: two contracts that claim one name and version in one catalog are a clash and not a repeat, and the message names the package twice.
	/// </summary>
	[Fact]
	public void TryRegister_OfTwoContractsThatClaimOneName_ThrowsAndNamesThePackageTwice()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Acme(services, scope);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IBetaSteps), [(ECHO, V1)]));

		// Assert
		Assert.Equal(Clash("step", ECHO, V1, OWNER_A, OWNER_A), exception.Message);
	}

	/// <summary>
	/// Verifies the name ledger, refused vector: the clash is on the final name, so a pack whose name is the key of a domain and a pack that is registered under that key clash, and the message names both packages and the final name.
	/// </summary>
	[Fact]
	public void TryRegister_OfAStepWhoseFinalNameAnotherPackageHolds_ThrowsAndNamesBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Step(services, scope, "a", OWNER_A, typeof(IAlphaSteps), [("a/Sample/Echo", V1)]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, "Sample", OWNER_B, typeof(IBetaSteps), [("Sample/Echo", V1)], "a"));

		// Assert
		Assert.Equal(Clash("step", "a/Sample/Echo", V1, OWNER_A, OWNER_B), exception.Message);
	}

	/// <summary>
	/// Verifies that the message of a clash writes the credential domain key safely: the key comes from the host and is the one free text of a final name, so a line break or a long text in it is written as question marks and cut, and never reaches the message as it is.
	/// </summary>
	[Fact]
	public void TryRegister_OfAClashInAKeyedDomain_WritesTheKeySafely()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		string key = "lab\r\nforged" + new string('x', 200);
		_ = Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], key);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IBetaSteps), [(ECHO, V1)], key));

		// Assert
		Assert.Equal(Clash("step", "lab??forged" + new string('x', 53) + "/Acme/Echo", V1, OWNER_A, OWNER_A), exception.Message);
	}

	/// <summary>
	/// Verifies that a refused clash records nothing: the names that came before the clash in the list are free in the credential domain of the refused call, with the same case and with another case (which would derive the operation that the
	/// refused call did not keep), and so is the pack, for another package.
	/// </summary>
	[Fact]
	public void TryRegister_AfterAClash_HasRecordedNothingOfTheRefusedCall()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		int calls = 0;
		_ = Step(services, scope, "a", OWNER_A, typeof(IAlphaSteps), [("a/Sample/Echo", V1)]);

		// Act
		Assert.Throws<InvalidOperationException>(() => Step(services, scope, "Sample", OWNER_B, typeof(IBetaSteps), [("Sample/Other", V1), ("Sample/Another", V1), ("Sample/Echo", V1)], "a", () => calls++));
		bool sameName = Step(services, scope, "Sample", OWNER_C, typeof(IBetaSteps), [("Sample/Other", V1)], "a", () => calls++);
		bool sameOperation = Step(services, scope, "Sample", OWNER_C, typeof(IGammaSteps), [("Sample/ANOTHER", V1)], "a", () => calls++);

		// Assert
		Assert.True(sameName);
		Assert.True(sameOperation);
		Assert.Equal(2, calls);
	}

	/// <summary>
	/// Verifies that the message of a clash says which kind of work is contributed twice, in the words of each kind.
	/// </summary>
	/// <param name="kind">The kind.</param>
	/// <param name="word">The word that the message uses for it.</param>
	[Theory]
	[InlineData(ContributionKind.Step, "step")]
	[InlineData(ContributionKind.Workflow, "workflow")]
	[InlineData(ContributionKind.Activity, "activity")]
	[InlineData(ContributionKind.Orchestration, "orchestration")]
	public void TryRegister_OfTwoContractsThatClaimOneName_NamesTheKindInTheMessage(ContributionKind kind, string word)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Register(services, scope, kind, PACK, OWNER_A, null, typeof(IAlphaSteps), [(ECHO, V1)]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Register(services, scope, kind, PACK, OWNER_A, null, typeof(IBetaSteps), [(ECHO, V1)]));

		// Assert
		Assert.Equal(Clash(word, ECHO, V1, OWNER_A, OWNER_A), exception.Message);
	}

	/// <summary>
	/// Verifies that two entries of one call that claim one name and version clash, and that nothing of the call is recorded.
	/// </summary>
	[Fact]
	public void TryRegister_WithOneNameTwiceInTheList_ThrowsAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1), (ECHO, V1)]));
		bool afterwards = Acme(services, scope);

		// Assert
		Assert.Equal(Clash("step", ECHO, V1, OWNER_A, OWNER_A), exception.Message);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies the name ledger, accepted vector: one name with two versions does not clash, and a name registered with a version that another registration does not hold is free.
	/// </summary>
	[Fact]
	public void TryRegister_OfAnotherVersionOfAName_DoesNotClash()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Acme(services, scope);

		// Act
		bool otherVersion = Step(services, scope, PACK, OWNER_A, typeof(IBetaSteps), [(ECHO, V2)]);
		bool twoVersions = Step(services, scope, PACK, OWNER_A, typeof(IGammaSteps), [("Acme/Twice", V1), ("Acme/Twice", V2)]);

		// Assert
		Assert.True(otherVersion);
		Assert.True(twoVersions);
	}

	/// <summary>
	/// Verifies that the name ledger is kept for each catalog: the same name and version in another scope, and in another kind, is not a clash.
	/// </summary>
	[Fact]
	public void TryRegister_OfOneNameInAnotherScopeOrKind_DoesNotClash()
	{
		// Arrange
		ServiceCollection services = new();
		object workerOne = new();
		object workerTwo = new();
		_ = Acme(services, workerOne);

		// Act
		bool otherScope = Step(services, workerTwo, PACK, OWNER_A, typeof(IBetaSteps), [(ECHO, V1)]);
		bool otherKind = Register(services, workerOne, ContributionKind.Workflow, PACK, OWNER_A, null, typeof(IBetaSteps), [(ECHO, V1)]);

		// Assert
		Assert.True(otherScope);
		Assert.True(otherKind);
	}

	/// <summary>
	/// Verifies where the name policy puts the key: a step is registered under the key, so one name of one pack under no key and under a key is two final names and does not clash, and a workflow is registered without the key, so the same two
	/// registrations are one final name and clash.
	/// </summary>
	[Fact]
	public void TryRegister_PutsTheKeyInFrontOfAStepAndNotInFrontOfAWorkflow()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1)]);
		_ = Register(services, scope, ContributionKind.Workflow, "Sample", OWNER_A, null, typeof(IAlphaSteps), [("Sample/Flow", V1)]);

		// Act
		bool keyedStep = Step(services, scope, "Sample", OWNER_A, typeof(IBetaSteps), [("Sample/Echo", V1)], LAB);
		InvalidOperationException workflow = Assert.Throws<InvalidOperationException>(() => Register(services, scope, ContributionKind.Workflow, "Sample", OWNER_A, LAB, typeof(IBetaSteps), [("Sample/Flow", V1)]));

		// Assert
		Assert.True(keyedStep);
		Assert.Equal(Clash("workflow", "Sample/Flow", V1, OWNER_A, OWNER_A), workflow.Message);
	}

	/// <summary>
	/// Verifies the same rule for the two kinds of the second engine: an activity takes the key and an orchestration does not.
	/// </summary>
	[Fact]
	public void TryRegister_PutsTheKeyInFrontOfAnActivityAndNotInFrontOfAnOrchestration()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Register(services, scope, ContributionKind.Activity, "Sample", OWNER_A, null, typeof(IAlphaSteps), [("Sample/Echo", V1)]);
		_ = Register(services, scope, ContributionKind.Orchestration, "Sample", OWNER_A, null, typeof(IAlphaSteps), [("Sample/Flow", V1)]);

		// Act
		bool keyedActivity = Register(services, scope, ContributionKind.Activity, "Sample", OWNER_A, LAB, typeof(IBetaSteps), [("Sample/Echo", V1)]);
		InvalidOperationException orchestration = Assert.Throws<InvalidOperationException>(() => Register(services, scope, ContributionKind.Orchestration, "Sample", OWNER_A, LAB, typeof(IBetaSteps), [("Sample/Flow", V1)]));

		// Assert
		Assert.True(keyedActivity);
		Assert.Equal(Clash("orchestration", "Sample/Flow", V1, OWNER_A, OWNER_A), orchestration.Message);
	}

	/// <summary>
	/// Verifies the operation ledger, refused vectors: two names that differ and derive one operation clash, whether the two registrations are in one catalog or in two workers of one collection, and the message names both names, the
	/// operation and both packages.
	/// </summary>
	/// <param name="sameScope">Whether the two registrations share a scope.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TryRegister_OfTwoNamesThatDeriveOneOperation_ThrowsAndNamesBothPackages(bool sameScope)
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1)]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, sameScope ? scope : new object(), "sample", OWNER_B, typeof(IBetaSteps), [("sample/Echo", V1)]));

		// Assert
		Assert.Equal(OperationClash("Sample/Echo", "sample/Echo", "sample.echo", OWNER_A, OWNER_B), exception.Message);
	}

	/// <summary>
	/// Verifies that the operation is shared by the steps and the activities of a collection: an activity whose name derives the operation of a step is refused.
	/// </summary>
	[Fact]
	public void TryRegister_OfAnActivityWhoseOperationAStepHolds_ThrowsAndNamesBothPackages()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1)]);

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Register(services, scope, ContributionKind.Activity, "sample", OWNER_B, null, typeof(IBetaSteps), [("sample/Echo", V1)]));

		// Assert
		Assert.Equal(OperationClash("Sample/Echo", "sample/Echo", "sample.echo", OWNER_A, OWNER_B), exception.Message);
	}

	/// <summary>
	/// Verifies that two names of one call that derive one operation clash, and that nothing of the call is recorded.
	/// </summary>
	[Fact]
	public void TryRegister_WithTwoNamesInTheListThatDeriveOneOperation_ThrowsAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1), ("Sample/echo", V1)]));
		bool afterwards = Step(services, scope, "Sample", OWNER_B, typeof(IAlphaSteps), [("Sample/echo", V1)]);

		// Assert
		Assert.Equal(OperationClash("Sample/Echo", "Sample/echo", "sample.echo", OWNER_A, OWNER_A), exception.Message);
		Assert.True(afterwards);
	}

	/// <summary>
	/// Verifies that a refused operation clash records nothing of the refused call: the names before the clash and the pack are free for another package.
	/// </summary>
	[Fact]
	public void TryRegister_AfterAnOperationClash_HasRecordedNothingOfTheRefusedCall()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		_ = Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1)]);
		Assert.Throws<InvalidOperationException>(() => Step(services, scope, "sample", OWNER_B, typeof(IBetaSteps), [("sample/Other", V1), ("sample/Echo", V1)]));

		// Act
		bool otherPackage = Step(services, scope, "sample", OWNER_C, typeof(IBetaSteps), [("sample/Other", V1)]);

		// Assert
		Assert.True(otherPackage);
	}

	/// <summary>
	/// Verifies the operation ledger, accepted vectors: versions of one name share the operation, one pack in two credential domains shares it, and a step and an activity of one name share it.
	/// </summary>
	[Fact]
	public void TryRegister_OfTheSameNameInManyVersionsDomainsAndKinds_SharesTheOperation()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		object other = new();

		// Act
		bool versions = Step(services, scope, "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1), ("Sample/Echo", V2)]);
		bool lab = Step(services, scope, "Sample", OWNER_A, typeof(IBetaSteps), [("Sample/Echo", V1)], LAB);
		bool prod = Step(services, other, "Sample", OWNER_A, typeof(IBetaSteps), [("Sample/Echo", V1)], "prod");
		bool activity = Register(services, scope, ContributionKind.Activity, "Sample", OWNER_A, null, typeof(IAlphaSteps), [("Sample/Echo", V1)]);

		// Assert
		Assert.True(versions);
		Assert.True(lab);
		Assert.True(prod);
		Assert.True(activity);
	}

	/// <summary>
	/// Verifies that a workflow and an orchestration have no operation: two that would derive one operation, by two packages, are not a clash.
	/// </summary>
	[Fact]
	public void TryRegister_OfWorkflowsAndOrchestrationsThatWouldDeriveOneOperation_DoesNotClash()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		bool workflow = Register(services, scope, ContributionKind.Workflow, "Sample", OWNER_A, null, typeof(IAlphaSteps), [("Sample/Flow", V1)]);
		bool otherCase = Register(services, scope, ContributionKind.Workflow, "sample", OWNER_B, null, typeof(IBetaSteps), [("sample/Flow", V1)]);
		bool orchestration = Register(services, scope, ContributionKind.Orchestration, "SAMPLE", OWNER_C, null, typeof(IGammaSteps), [("SAMPLE/Flow", V1)]);

		// Assert
		Assert.True(workflow);
		Assert.True(otherCase);
		Assert.True(orchestration);
	}

	/// <summary>
	/// Verifies that the operation ledger belongs to the collection: the same two names in another collection are not a clash.
	/// </summary>
	[Fact]
	public void TryRegister_OfTwoNamesThatDeriveOneOperation_InTwoCollections_DoesNotClash()
	{
		// Arrange
		ServiceCollection one = new();
		ServiceCollection two = new();
		_ = Step(one, new object(), "Sample", OWNER_A, typeof(IAlphaSteps), [("Sample/Echo", V1)]);

		// Act
		bool registered = Step(two, new object(), "sample", OWNER_B, typeof(IBetaSteps), [("sample/Echo", V1)]);

		// Assert
		Assert.True(registered);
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

	/// <summary>
	/// Verifies that the record is made after the engine call succeeded: a call that throws is not recorded, the exception reaches the caller as it is, and another package can still take the pack and the names.
	/// </summary>
	[Fact]
	public void TryRegister_WhenTheEngineCallThrows_RecordsNothing_AndLetsTheExceptionThrough()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();
		InvalidOperationException boom = new("The engine refused.");

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => throw boom));
		bool otherOwner = Step(services, scope, PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]);
		bool repeated = Step(services, scope, PACK, OWNER_B, typeof(IAlphaSteps), [(ECHO, V1)]);

		// Assert
		Assert.Same(boom, exception);
		Assert.True(otherOwner);
		Assert.False(repeated);
	}

	/// <summary>
	/// Verifies that the engine call is the last step: the names are recorded only after it ran, so a call of the engine that looks at the ledger by registering in the same ledger is refused with fixed text, and the outer call is not recorded.
	/// </summary>
	[Fact]
	public void TryRegister_FromTheEngineCallOfTheSameCollection_ThrowsAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		object scope = new();

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => Step(services, scope, "Beta", OWNER_B, typeof(IBetaSteps), [("Beta/Echo", V1)])));
		bool outer = Acme(services, scope);
		bool inner = Step(services, scope, "Beta", OWNER_B, typeof(IBetaSteps), [("Beta/Echo", V1)]);

		// Assert
		Assert.Equal(REENTRY, exception.Message);
		Assert.True(outer);
		Assert.True(inner);
	}

	/// <summary>
	/// Verifies that the engine call may register in the ledger of another collection, which is another lock.
	/// </summary>
	[Fact]
	public void TryRegister_FromTheEngineCallOfAnotherCollection_Registers()
	{
		// Arrange
		ServiceCollection outer = new();
		ServiceCollection inner = new();
		bool innerRegistered = false;

		// Act
		bool outerRegistered = Step(outer, new object(), PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () => innerRegistered = Acme(inner, new object()));

		// Assert
		Assert.True(outerRegistered);
		Assert.True(innerRegistered);
	}

	/// <summary>
	/// Verifies the atomicity of the first call: many callers of one key, started together on a fresh collection, register once between them, run the engine call once, and the others get <see langword="false"/>. A second ledger made by the race
	/// would register once more, so this also proves that the collection has one ledger.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfOneKeyFromManyThreads_RegistersOnce_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 60;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			int calls = 0;
			using Barrier start = new(CALLERS);

			// Act
			Task<bool>[] callers = [.. Enumerable.Range(0, CALLERS).Select(_ => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					return Step(services, scope, PACK, OWNER_A, typeof(IAlphaSteps), [(ECHO, V1)], register: () =>
					{
						_ = Interlocked.Increment(ref calls);
						Widen();
					});
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			bool[] results = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			Assert.Equal(1, results.Count(static result => result));
			Assert.Equal(1, calls);
			Assert.False(Acme(services, scope));
		}
	}

	/// <summary>
	/// Verifies the atomicity of the pack: many owners that ask for one pack together, on a fresh collection, give one winner, who runs the engine call once, and every other owner is refused naming the winner.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfOnePackFromManyOwners_HasOneWinner_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 60;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			int calls = 0;
			using Barrier start = new(CALLERS);

			// Act
			Task<(string Owner, Exception? Failure, bool Registered)>[] callers = [.. Enumerable.Range(0, CALLERS).Select(index => Task.Factory.StartNew(
				() =>
				{
					string owner = $"Contoso.NetTiller.Owner{index}";
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					try
					{
						return (owner, (Exception?)null, Step(services, scope, PACK, owner, typeof(IAlphaSteps), [(ECHO, V1)], register: () =>
						{
							_ = Interlocked.Increment(ref calls);
							Widen();
						}));
					}
					catch (InvalidOperationException exception)
					{
						return (owner, exception, false);
					}
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			(string Owner, Exception? Failure, bool Registered)[] results = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			(string Owner, Exception? Failure, bool Registered) winner = Assert.Single(results, static result => result.Registered);
			Assert.Equal(1, calls);
			Assert.Equal(CALLERS - 1, results.Count(static result => result.Failure is not null));
			Assert.All(results.Where(static result => result.Failure is not null), result => Assert.Equal(PackOwner(PACK, winner.Owner, result.Owner), result.Failure!.Message));
		}
	}

	/// <summary>
	/// Verifies the atomicity of the operation: two packs that derive one operation, asked for together, give one winner and one refusal that names both, whichever came first, so the check of the operation and the record of the name are one step.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfTwoNamesThatDeriveOneOperation_FromTwoThreads_HasOneWinner_AcrossManyFreshCollections()
	{
		// Arrange
		const int ROUNDS = 100;

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			using Barrier start = new(2);

			// Act
			Task<InvalidOperationException?> Race(string pack, string owner, Type contract) => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					try
					{
						_ = Step(services, new object(), pack, owner, contract, [(pack + "/Echo", V1)], register: Widen);
						return null;
					}
					catch (InvalidOperationException exception)
					{
						return exception;
					}
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default);

			InvalidOperationException?[] failures = await Task.WhenAll(Race("Sample", OWNER_A, typeof(IAlphaSteps)), Race("sample", OWNER_B, typeof(IBetaSteps))).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);

			// Assert
			InvalidOperationException failure = Assert.Single(failures.OfType<InvalidOperationException>());
			Assert.Contains("'sample.echo'", failure.Message, StringComparison.Ordinal);
			Assert.Contains(OWNER_A, failure.Message, StringComparison.Ordinal);
			Assert.Contains(OWNER_B, failure.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that registrations that do not meet are not lost to each other: many packs registered together on one collection and one scope, in several rounds on fresh collections, are all recorded, and each is a repeat afterwards.
	/// </summary>
	/// <returns>A task that completes when the rounds are done.</returns>
	[Fact]
	public async Task TryRegister_OfManyPacksFromManyThreads_RecordsEveryPack_AcrossManyFreshCollections()
	{
		// Arrange
		const int CALLERS = 8;
		const int ROUNDS = 30;
		string[] packs = [.. Enumerable.Range(0, CALLERS).Select(static index => $"Pack{index}")];

		for (int round = 0; round < ROUNDS; round++)
		{
			ServiceCollection services = new();
			object scope = new();
			using Barrier start = new(CALLERS);

			// Act
			Task<bool>[] callers = [.. packs.Select(pack => Task.Factory.StartNew(
				() =>
				{
					Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(30)));
					return Step(services, scope, pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)], register: Widen);
				},
				TestContext.Current.CancellationToken,
				TaskCreationOptions.LongRunning,
				TaskScheduler.Default))];
			bool[] first = await Task.WhenAll(callers).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken).ConfigureAwait(true);
			bool[] again = [.. packs.Select(pack => Step(services, scope, pack, OWNER_A, typeof(IAlphaSteps), [(pack + "/Echo", V1)]))];

			// Assert
			Assert.All(first, Assert.True);
			Assert.All(again, Assert.False);
		}
	}

	private interface IAlphaSteps;

	private interface IBetaSteps;

	private interface IGammaSteps;
}
