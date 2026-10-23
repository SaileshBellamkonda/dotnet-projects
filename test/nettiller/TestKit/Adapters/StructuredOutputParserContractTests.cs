// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="StructuredOutputParserContractScenarios"/>: derive a test class in the test project of an <see cref="IStructuredOutputParser"/> implementation, supply its
/// harness, and every scenario of the structured output parser contract runs against that parser as a test of the same name.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class StructuredOutputParserContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<IStructuredOutputParserContractHarness> CreateHarnessAsync();

	/// <summary>Name is a non-blank string and Name and Priority give the same answer on every read.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Identity_IsStableAndNotBlank() => RunAsync(nameof(Identity_IsStableAndNotBlank));

	/// <summary>Priority is read the same on every read, is not negative, and lies ahead of the CLI adapter band unless the harness says the parser belongs with the adapter of the host's CLI parser.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Priority_IsInADocumentedBandAndStable() => RunAsync(nameof(Priority_IsInADocumentedBandAndStable));

	/// <summary>TryParse: a null platform, command or output is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_WithANullArgument_ThrowsArgumentNull() => RunAsync(nameof(TryParse_WithANullArgument_ThrowsArgumentNull));

	/// <summary>TryParse: a call the parser covers answers Parsed with a document and the reason None.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_ForACoveredCall_ReturnsAParsedDocument() => RunAsync(nameof(TryParse_ForACoveredCall_ReturnsAParsedDocument));

	/// <summary>TryParse: a call the parser does not cover answers NotFound or Failed with a reason and no document, and does not throw.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_ForAnUncoveredCall_ReturnsNotFoundOrFailedWithoutADocument() => RunAsync(nameof(TryParse_ForAnUncoveredCall_ReturnsNotFoundOrFailedWithoutADocument));

	/// <summary>TryParse: an empty output is answered, not thrown at; it is never a document-less Parsed.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_ForAnEmptyOutput_DoesNotThrow() => RunAsync(nameof(TryParse_ForAnEmptyOutput_DoesNotThrow));

	/// <summary>A parser is shared by every call of the domain and must be safe for concurrent calls, with the same answer for the same call.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_Concurrently_NeverFails() => RunAsync(nameof(TryParse_Concurrently_NeverFails));

	/// <summary>TryParse observes cancellation: it throws OperationCanceledException or, if it needs no wait, answers as it would without the token; it never fails otherwise.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryParse_WithACancelledToken_CancelsOrAnswersAsWithoutIt() => RunAsync(nameof(TryParse_WithACancelledToken_CancelsOrAnswersAsWithoutIt));

	private async Task RunAsync(string name)
	{
		ContractScenario<IStructuredOutputParserContractHarness> scenario = StructuredOutputParserContractScenarios.Find(name);
		await using IStructuredOutputParserContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
