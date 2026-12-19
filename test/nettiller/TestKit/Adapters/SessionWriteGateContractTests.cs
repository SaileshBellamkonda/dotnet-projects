// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="SessionWriteGateContractScenarios"/>: derive a test class in the test project of an <see cref="ISessionWriteGate"/> implementation, supply its harness, and every scenario of the
/// session write gate contract runs against that gate as a test of the same name.
/// </summary>
/// <remarks>
/// A scenario that does not apply to the gate (the harness says it cannot be made to fail, or that it keeps state between writes, or it lists no sample of a kind the scenario needs) is reported as skipped with the reason. Every test has
/// a time limit, so a gate that hangs fails the run with a message from the scenario, or at the latest by the limit, and never hangs it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class SessionWriteGateContractTests
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<ISessionWriteGateContractHarness> CreateHarnessAsync();

	/// <summary>A write that the gate allows is made as it was given: the device gets the text, whatever the kind of write, and the call returns as it does for a session with no gate.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Write_AllowedByTheGate_ReachesTheDeviceUnchanged() => RunAsync(nameof(Write_AllowedByTheGate_ReachesTheDeviceUnchanged));

	/// <summary>A write that the gate denies is refused with a DeviceUnsupportedException of fixed text before anything is written, so the device is sent nothing, not even the Enter that finds the prompt.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Write_DeniedByTheGate_IsRefusedBeforeAnythingIsWritten() => RunAsync(nameof(Write_DeniedByTheGate_IsRefusedBeforeAnythingIsWritten));

	/// <summary>A refusal is not remembered as consent or as a lock: the same denied write is refused again, a write that was allowed is allowed again, and the session whose write was refused is still usable.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Write_AfterARefusal_IsDecidedAsBefore() => RunAsync(nameof(Write_AfterARefusal_IsDecidedAsBefore));

	/// <summary>A configuration send whose list holds a denied line is refused as a whole, wherever the line stands in the list, before the first line is written: no line, and not the configuration-mode command, reaches the device. A denied configuration-mode command or save refuses the send in the same way.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task SendConfig_WithADeniedLine_IsRefusedAsAWholeBeforeAnyLineIsWritten() => RunAsync(nameof(SendConfig_WithADeniedLine_IsRefusedAsAWholeBeforeAnyLineIsWritten));

	/// <summary>The gate is told the kind and the text of each write as the session is about to make it, without the white space at the end of a command or a line, and verbatim for a raw write, together with the device type.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_ForEachWrite_IsToldItsKindAndText() => RunAsync(nameof(Gate_ForEachWrite_IsToldItsKindAndText));

	/// <summary>A configuration send asks the gate about the whole list, in order, before anything is written, and then about each line again as it is written, so a gate has to decide on a request that holds several writes; when the harness allows a configuration-mode command or a save, the request holds them too, around the lines, in the order the session writes them.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_ForAConfigSend_IsToldTheWholeListBeforeTheFirstLineIsWritten() => RunAsync(nameof(Gate_ForAConfigSend_IsToldTheWholeListBeforeTheFirstLineIsWritten));

	/// <summary>A typed operation is judged once, on all of its intents together.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_ForSeveralOperationIntents_DecidesThemTogether() => RunAsync(nameof(Gate_ForSeveralOperationIntents_DecidesThemTogether));

	/// <summary>The request of an upload is asked of the gate once, by the client, before it takes a lease or opens a connection: the gate is told one write of the kind FileTransfer whose text is the direction and the path of the file (the file system joined to the remote path when one is named, else the remote path as given), never the local path or the content; a refusal is the fixed text of every refusal with nothing opened, and a gate that cannot decide does not let the upload through.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_ForAnUpload_IsAskedOnceBeforeAnythingIsOpenedAndNeverAllowedWhileFailing() => RunAsync(nameof(Gate_ForAnUpload_IsAskedOnceBeforeAnythingIsOpenedAndNeverAllowedWhileFailing));

	/// <summary>A gate that cannot decide does not let a write through: the write is refused with a DeviceUnsupportedException of fixed text that quotes neither the write nor what the gate threw, and nothing is written.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_WhenItFails_DeniesTheWriteWithAFixedText() => RunAsync(nameof(Gate_WhenItFails_DeniesTheWriteWithAFixedText));

	/// <summary>When the harness sets a time bound, a gate whose decision never comes does not hold a write for ever and does not let it through: the upload that it was asked about is refused at the bound with the fixed text of every refusal and the reason code governance.timeout, and nothing is opened for it.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_WhenItNeverAnswers_IsNotLetThroughAtTheBound() => RunAsync(nameof(Gate_WhenItNeverAnswers_IsNotLetThroughAtTheBound));

	/// <summary>A gate that is asked with a token that is already cancelled ends with a cancellation or a decision, and the decision is never an allowance for a write that it denies with a live token.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_WithACancelledToken_NeverAllowsADeniedWrite() => RunAsync(nameof(Gate_WithACancelledToken_NeverAllowsADeniedWrite));

	/// <summary>Sessions that ask one gate at the same time each get the decision for their own write: a write that is denied is not let through by a write that is allowed, and the other way round.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact(Timeout = 120_000)]
	public Task Gate_CalledFromSessionsAtOnce_DecidesEachCallOnItsOwn() => RunAsync(nameof(Gate_CalledFromSessionsAtOnce_DecidesEachCallOnItsOwn));

	private async Task RunAsync(string name)
	{
		ContractScenario<ISessionWriteGateContractHarness> scenario = SessionWriteGateContractScenarios.Find(name);
		await using ISessionWriteGateContractHarness harness = await CreateHarnessAsync();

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
