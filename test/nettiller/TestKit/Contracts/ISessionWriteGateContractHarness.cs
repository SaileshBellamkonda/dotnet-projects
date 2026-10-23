// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// What an implementation of <see cref="ISessionWriteGate"/> supplies to <see cref="SessionWriteGateContractScenarios"/>: the gate, the writes it allows and the writes it denies, and, when it can, a gate that fails.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the gate as a session uses it: each scenario opens a real <see cref="DeviceSession"/> over a scripted Cisco IOS device (device type <c>cisco_ios</c>, no client call, so a request carries no
/// <see cref="WriteGateRequest.Operation"/>), hands the gate to it through <see cref="DeviceConnectionOptions.WriteGate"/>, and drives the writes below through the entries of the session that carry text of a caller. What the
/// session does with a gate that fails, how it composes several gates, and the audit of a refusal belong to the container and the client, which have their own tests. One scenario asks about an upload instead, which only the client does: it runs a client over a scripted device with the gate registered as a container registers it, and
/// needs no sample from the harness.
/// </para>
/// <para>
/// A gate that judges the device type or the operation states the writes it allows and denies for that case: <c>cisco_ios</c> and no operation. The scenarios drive samples of the kinds <see cref="WriteKind.Command"/>
/// (<see cref="DeviceSession.SendCommandAsync"/>), <see cref="WriteKind.ConfigLine"/> (<see cref="DeviceSession.SendConfigAsync"/>) and <see cref="WriteKind.Raw"/> (<see cref="DeviceSession.WriteAsync"/>) one at a time.
/// </para>
/// <para>
/// A sample of the kind <see cref="WriteKind.ConfigModeCommand"/> or <see cref="WriteKind.Save"/> is judged where a configuration send carries it, around its lines. A <b>denied</b> one must refuse a send of allowed lines before
/// anything is written. An <b>allowed</b> one is put in the request that the gate is told about, and the send is made: the configuration-mode command must be the one that the scripted Cisco IOS device enters configuration mode
/// with (<c>configure terminal</c>), and the text of the save of a configuration send is empty. A gate that denies neither lists no sample of either kind, and the scenarios then carry neither. A sample of
/// the kind <see cref="WriteKind.Commit"/> is ignored, because the scripted device has no commit model. A scenario that needs a kind that neither list holds is reported as not applicable.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a service or a connection of its own. The texts of the samples are single lines, and no text of a sample is part of a reason code of the gate, so
/// that a refusal that quotes its reason code is not taken for one that quotes the text. The scenarios look for the text of a sample in the refusal that the session raises, which is fixed text of its own, so a sample whose
/// text is a word of that fixed text (<c>write</c>, <c>line</c>, <c>device</c>) would be taken for a quotation: choose texts that the fixed text cannot contain.
/// </para>
/// </remarks>
public interface ISessionWriteGateContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the gate.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	SessionWriteGateContractCapabilities Capabilities { get; }

	/// <summary>Gets the gate under test, as the container hands it to a session.</summary>
	/// <value>The gate; it is shared by every session of the scenario, as the container shares it.</value>
	ISessionWriteGate Gate { get; }

	/// <summary>Gets writes that the gate allows.</summary>
	/// <value>
	/// At least one write of the kind <see cref="WriteKind.Command"/> for most scenarios, and one of the kind <see cref="WriteKind.ConfigLine"/> for the configuration scenarios; a <see cref="WriteKind.ConfigModeCommand"/> and a
	/// <see cref="WriteKind.Save"/> that the gate allows are carried by the configuration send that is told to the gate. A gate that allows a text allows it whatever it is asked together with (a request is denied only because one
	/// of its writes is). The text of a <see cref="WriteKind.Raw"/> sample is written verbatim, so it may end in a line break.
	/// </value>
	IReadOnlyList<GatedWrite> Allowed { get; }

	/// <summary>Gets writes that the gate denies.</summary>
	/// <value>
	/// At least one write of the kind <see cref="WriteKind.Command"/> for most scenarios, and one of the kind <see cref="WriteKind.ConfigLine"/> for the configuration scenarios; a <see cref="WriteKind.ConfigModeCommand"/> or a
	/// <see cref="WriteKind.Save"/> that the gate denies refuses a configuration send of allowed lines. Every one is denied whatever it is asked together with.
	/// </value>
	IReadOnlyList<GatedWrite> Denied { get; }

	/// <summary>Creates a gate of the same implementation whose decision cannot be made.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the gate; the harness disposes whatever it created for it. Whatever the gate does when it fails (throws, faults, answers nothing, or denies with a code of its own), it must not allow the write.
	/// It is only called when <see cref="SessionWriteGateContractCapabilities.CanFail"/> is <see langword="true"/>, and the scenario judges it with the samples of <see cref="Allowed"/>.
	/// </returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken);

	/// <summary>Creates a gate of the same implementation whose decision never comes.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the gate; the harness disposes whatever it created for it. The gate waits for a dependency that never answers, asynchronously: it returns a task that does not end, and never blocks the
	/// thread that asks it. It is only called when <see cref="SessionWriteGateContractCapabilities.CallBound"/> is set, and the scenario judges it behind the time bound of the container: a write that it was asked about must not be made.
	/// </returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken);
}
