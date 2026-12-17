// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class ContributionsTests
{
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
}
