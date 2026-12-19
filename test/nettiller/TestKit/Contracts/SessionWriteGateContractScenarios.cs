// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The scenarios every <see cref="ISessionWriteGate"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the gate as a session uses it, with a real <see cref="DeviceSession"/> over a scripted device: a write that the gate allows reaches the device as it was given; a write that it denies is refused with a
/// <see cref="DeviceUnsupportedException"/> before anything of it is written, and the session stays usable; a configuration send is refused as a whole when any one of its lines is denied, wherever the line stands in the list, and when its
/// configuration-mode command or its save is denied; the gate is told the kind and the text of each write, and the whole request of a send (the configuration-mode command and the save included) before the first line is written;
/// a gate that fails does not let a write through; a gate that is asked with a cancelled token never allows
/// what it denies; and sessions that ask the gate at the same time each get the decision for their own write. The scenarios that depend on what the gate says about itself (it can be made to fail, it decides each write on its
/// own) run only for a harness whose <see cref="SessionWriteGateContractCapabilities"/> say so, and are reported as not applicable otherwise.
/// </para>
/// <para>
/// Some of what a scenario checks only the session can break: what it tells the gate (the kind and the text of each write, no commit detail for a write that is not a commit, the whole request of a send before the first line is
/// written), the fixed text of a refusal, the state of the session after it, and that nothing is written for a refused write. The scenarios check those with the gate in the loop, because that is where a registered gate is held to
/// them, and they fail for a gate that refuses the writes it is told about; the session has tests of its own for the rest.
/// </para>
/// <para>
/// The scenarios do not check what is particular to one implementation: the rules of a gate, the reason codes it chooses, or how it fails. They never read a clock: a scenario that needs two calls in flight together
/// brings them together with a handshake, and the time bound of a wait is only a guard against a gate that hangs, so a gate that hangs fails the scenario with a message instead of hanging the run. The set uses no
/// reflection and no test framework; the xunit adapter is <c>SessionWriteGateContractTests</c>.
/// </para>
/// </remarks>
public static partial class SessionWriteGateContractScenarios
{
	/// <summary>Lists the scenarios of the session write gate contract.</summary>
	/// <value>The scenarios, in the order of the contract: what is allowed, what is denied, what follows a refusal, a configuration send, what the gate is told, a gate that fails, a gate that never answers, cancellation, concurrency.</value>
	public static IReadOnlyList<ContractScenario<ISessionWriteGateContractHarness>> All { get; } =
	[
		new("Write_AllowedByTheGate_ReachesTheDeviceUnchanged", "A write that the gate allows is made as it was given: the device gets the text, whatever the kind of write, and the call returns as it does for a session with no gate.", AllowedAsync),
		new("Write_DeniedByTheGate_IsRefusedBeforeAnythingIsWritten", "A write that the gate denies is refused with a DeviceUnsupportedException of fixed text before anything is written, so the device is sent nothing, not even the Enter that finds the prompt.", DeniedAsync),
		new("Write_AfterARefusal_IsDecidedAsBefore", "A refusal is not remembered as consent or as a lock: the same denied write is refused again, a write that was allowed is allowed again, and the session whose write was refused is still usable.", AfterARefusalAsync),
		new("SendConfig_WithADeniedLine_IsRefusedAsAWholeBeforeAnyLineIsWritten", "A configuration send whose list holds a denied line is refused as a whole, wherever the line stands in the list, before the first line is written: no line, and not the configuration-mode command, reaches the device. A denied configuration-mode command or save refuses the send in the same way.", ConfigWholeAsync),
		new("Gate_ForEachWrite_IsToldItsKindAndText", "The gate is told the kind and the text of each write as the session is about to make it, without the white space at the end of a command or a line, and verbatim for a raw write, together with the device type.", ToldAsync),
		new("Gate_ForAConfigSend_IsToldTheWholeListBeforeTheFirstLineIsWritten", "A configuration send asks the gate about the whole list, in order, before anything is written, and then about each line again as it is written, so a gate has to decide on a request that holds several writes; when the harness allows a configuration-mode command or a save, the request holds them too, around the lines, in the order the session writes them.", ToldWholeListAsync),
		new("Gate_ForSeveralOperationIntents_DecidesThemTogether", "A typed operation asks the gate once with all of its intents: the gate allows a request of allowed intents, refuses one that holds a denied intent, and names a reason code that quotes none of them.", OperationIntentsAsync),
		new("Gate_ForAnUpload_IsAskedOnceBeforeAnythingIsOpenedAndNeverAllowedWhileFailing", "The request of an upload is asked of the gate once, by the client, before it takes a lease or opens a connection: the gate is told one write of the kind FileTransfer whose text is the direction and the path of the file (the file system joined to the remote path when one is named, else the remote path as given), never the local path or the content; a refusal is the fixed text of every refusal with nothing opened, and a gate that cannot decide does not let the upload through.", TransferAsync),
		new("Gate_WhenItFails_DeniesTheWriteWithAFixedText", "A gate that cannot decide does not let a write through: the write is refused with a DeviceUnsupportedException of fixed text that quotes neither the write nor what the gate threw, and nothing is written.", FailureAsync),
		new("Gate_WhenItNeverAnswers_IsNotLetThroughAtTheBound", "When the harness sets a time bound, a gate whose decision never comes does not hold a write for ever and does not let it through: the upload that it was asked about is refused at the bound with the fixed text of every refusal and the reason code governance.timeout, and nothing is opened for it.", HangsAsync),
		new("Gate_WithACancelledToken_NeverAllowsADeniedWrite", "A gate that is asked with a token that is already cancelled ends with a cancellation or a decision, and the decision is never an allowance for a write that it denies with a live token.", CancelledTokenAsync),
		new("Gate_CalledFromSessionsAtOnce_DecidesEachCallOnItsOwn", "Sessions that ask one gate at the same time each get the decision for their own write: a write that is denied is not let through by a write that is allowed, and the other way round.", ConcurrentAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ISessionWriteGateContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ISessionWriteGateContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no session write gate contract scenario named '{name}'.", nameof(name));
	}
}
