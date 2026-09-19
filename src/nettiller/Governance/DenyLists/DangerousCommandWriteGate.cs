// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The session write gate that refuses the text that the list of dangerous commands of the platform of a session denies, wherever the text comes from: the commands of a caller-defined operation, of a session that a caller holds, and of the batch and
/// configuration steps and activities of the product, which the command policy never sees.
/// </summary>
/// <remarks>
/// <para>
/// The gate reads the list of the platform that the device type of the request names, from the driver registry of the container, as <see cref="DangerousCommandPolicy"/> does, and answers with the same reason code, <see cref="DangerousCommandPolicy.DENIED_CODE"/>, and
/// nothing else: never the text or the command of the list that matched. A device type that no driver is registered for, or whose platform has no list, is allowed. It needs neither the actor nor the operation of the call, so a session that has no context is judged
/// by its text alone, and the gate decides at once and does not observe its token. Several gates are asked in registration order and a denial of any of them is a denial of the write (see <see cref="ISessionWriteGate"/>).
/// </para>
/// <para>
/// <b>What is judged.</b> The text of a command (<see cref="WriteKind.Command"/>), of a configuration line (<see cref="WriteKind.ConfigLine"/>), of the command that a caller chose to enter configuration mode (<see cref="WriteKind.ConfigModeCommand"/>), of a raw write
/// (<see cref="WriteKind.Raw"/>) and of a save command that a caller named (<see cref="WriteKind.Save"/>, empty when the platform's own command is used, which no list denies). A text of several lines is judged line by line (see
/// <see cref="DangerousCommandList.Denies"/>), which is how a raw write is judged: <c>show clock</c> and <c>reload</c> in one write are refused. A kind that is added to <see cref="WriteKind"/> later is judged as text too, so that a new kind is refused when its text
/// is on the list and not let through unseen. Two kinds are not judged: the comment of a commit (<see cref="WriteKind.Commit"/>), which is not a command of the device, and the direction and path of an upload (<see cref="WriteKind.FileTransfer"/>), which is no command either.
/// </para>
/// <para>
/// <b>How it differs from the gate of the policy engine.</b> The gate of the engine judges the text of every write, whatever its kind, as one text with the white space around it trimmed, and a rule of the engine is written for the text it expects. This gate leaves out the
/// comment of a commit and the text of an upload, because a comment that begins with a word of a list (<c>reboot after the upgrade</c>) is no command and a refusal of it would break a commit that is allowed, and it judges a text of several lines line by line, because a raw
/// write is the one write that can hold several commands. What neither judges is in the remarks of <see cref="ISessionWriteGate"/>: the text that the engine writes by itself (the login, the pager keys, the line that leaves a mode, the commands of a file transfer) stays ungated, a
/// session that was built by hand is governed only when its author sets <see cref="DeviceConnectionOptions.WriteGate"/>, and a raw write that is split across calls is judged call by call.
/// </para>
/// </remarks>
/// <param name="registry">The driver registry of the container.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated by the factory that registers it as an implementation of ISessionWriteGate, so it is not actually unused.")]
internal sealed class DangerousCommandWriteGate(DeviceDriverRegistry registry) : ISessionWriteGate
{
	private static readonly CommandPolicyDecision _allowed = CommandPolicyDecision.Allow();

	private static readonly CommandPolicyDecision _denied = CommandPolicyDecision.Deny(DangerousCommandPolicy.DENIED_CODE);

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!DangerousCommandList.TryGetFor(registry, request.DeviceType, out DangerousCommandList? list))
		{
			return ValueTask.FromResult(_allowed);
		}

		foreach (GatedWrite write in request.Writes)
		{
			if (write.Kind is not (WriteKind.Commit or WriteKind.FileTransfer) && list.Denies(write.Text))
			{
				return ValueTask.FromResult(_denied);
			}
		}

		return ValueTask.FromResult(_allowed);
	}
}
