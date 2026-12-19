// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="SessionTranscriptSinkContractScenarios"/>: derive a test class in the test project of an <see cref="ISessionTranscriptSink"/> implementation, supply its harness, and every
/// scenario of the transcript sink contract runs against that sink as a test of the same name.
/// </summary>
/// <remarks>
/// The scenarios test the sink side of the seam. A scenario that the harness states it cannot exercise (a store that cannot be made to fail) is reported as skipped with the reason.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class SessionTranscriptSinkContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ISessionTranscriptSinkContractHarness> CreateHarnessAsync();

	/// <summary>A transcript opened, appended to and disposed keeps every entry once, with its direction, text and offset, in the order it was appended.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Transcript_RoundTrip_StoresEveryEntryInOrder() => RunAsync(nameof(Transcript_RoundTrip_StoresEveryEntryInOrder));

	/// <summary>A sink opens one transcript per session: the entries of two sessions that are open at the same time are kept apart.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task OpenAsync_ForTwoSessions_StoresEachOnItsOwn() => RunAsync(nameof(OpenAsync_ForTwoSessions_StoresEachOnItsOwn));

	/// <summary>Appending to a transcript that was disposed does nothing, and disposing it again is harmless.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Transcript_UsedAfterDispose_DoesNothing() => RunAsync(nameof(Transcript_UsedAfterDispose_DoesNothing));

	/// <summary>Entries may be appended from several threads: the transcript serializes them, so each entry is kept once and whole, and the entries of one thread stay in order.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AppendAsync_Concurrently_StoresEveryEntryIntact() => RunAsync(nameof(AppendAsync_Concurrently_StoresEveryEntryIntact));

	/// <summary>An entry with a missing or empty text is accepted and kept with its direction; it is not an error.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AppendAsync_WithoutText_IsStoredWithItsDirection() => RunAsync(nameof(AppendAsync_WithoutText_IsStoredWithItsDirection));

	/// <summary>A failure of the store does not leave the sink as an exception: opening, appending and disposing a transcript over a store that fails complete without throwing.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Store_WhenItFails_NeverThrowsOutOfTheSink() => RunAsync(nameof(Store_WhenItFails_NeverThrowsOutOfTheSink));

	/// <summary>OpenAsync with a token that is already cancelled throws OperationCanceledException or opens a transcript that can be disposed; it never fails otherwise.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task OpenAsync_WithACancelledToken_CancelsOrOpens() => RunAsync(nameof(OpenAsync_WithACancelledToken_CancelsOrOpens));

	/// <summary>AppendAsync with a token that is already cancelled throws OperationCanceledException or stores the entry; it never fails otherwise, and the entries around it are kept intact.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task AppendAsync_WithACancelledToken_CancelsOrStores() => RunAsync(nameof(AppendAsync_WithACancelledToken_CancelsOrStores));

	[Fact]
	public Task AppendAsync_OfATypedMessage_KeepsCorrelationAndOperation() => RunAsync(nameof(AppendAsync_OfATypedMessage_KeepsCorrelationAndOperation));

	private async Task RunAsync(string name)
	{
		ContractScenario<ISessionTranscriptSinkContractHarness> scenario = SessionTranscriptSinkContractScenarios.Find(name);
		await using ISessionTranscriptSinkContractHarness harness = await CreateHarnessAsync();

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
