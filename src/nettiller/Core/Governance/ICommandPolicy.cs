// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Judges the commands of a request before anything is done for it: the plug-in point for a deny list of dangerous commands, a read-only mode, or an allow list.
/// </summary>
/// <remarks>
/// <para>
/// Register a policy with <c>AddCommandPolicy</c> on the builder (<see cref="GovernanceBuilderExtensions"/>). The reference policy (patterns, <see cref="CommandPolicyOptions"/>) is registered with a callback; your own policy
/// by type or as an instance. A policy is a singleton shared by every credential domain and by all callers, so it must be safe for concurrent calls and must not block.
/// </para>
/// <para>
/// <b>Where it runs.</b> The client asks the policies <b>next to its preflight</b>, for the members that send a command of the caller: <see cref="INetTillerClient.SendCommandAsync"/> (kind
/// <see cref="DeviceOperationKind.SendCommand"/>, one command), <see cref="INetTillerClient.SendCommandsAsync"/> (<see cref="DeviceOperationKind.SendCommands"/>), <see cref="INetTillerClient.SendConfigAsync"/>
/// (<see cref="DeviceOperationKind.SendConfig"/>, the configuration lines, preceded by the <see cref="ConfigOptions.ConfigModeCommand"/> that the caller chose when the send enters configuration mode, since that command is the
/// first text typed to the device) and a configuration read with a command of the caller (<see cref="ConfigRetrievalOptions.Command"/>, kind
/// <see cref="DeviceOperationKind.GetConfig"/>). That is before the credentials are looked up, before any filter, before the lease and before the connection, so a denied request opens nothing, takes no lease, and reaches no
/// filter or hook: the context of an operation holds no command text, and the policy is the one place that sees it. A request that is malformed (a line break inside a command, a null command) is refused by the preflight
/// first, and the policy never sees it. The policy is asked even for a batch with no commands, because it may refuse a kind of operation as a whole.
/// </para>
/// <para>
/// <b>What a policy sees.</b> Besides the commands, a policy is given a <see cref="PolicyContext"/>: the client member
/// that was called, the device type (the base key of the platform, the same over every session protocol), the host and
/// the port, the identity of the device, the credential domain of the client,
/// the name of its transport and the actor of the call (<see cref="PolicyContext.Actor"/>). That is what a rule needs to treat a platform, a site, a credential domain or a caller differently; the reference policy (<see cref="CommandPolicyOptions"/>)
/// judges the text alone and ignores it. The actor is asserted by the caller and not verified, so a rule on a role is as strong as the code that names the actor. The context is built before the credentials are looked up, so it holds no credential.
/// </para>
/// <para>
/// <b>A request for approval.</b> A policy that wants the approval hooks (<see cref="IApprovalHook"/>) to decide, and not to refuse, answers <see cref="CommandPolicyDecision.RequireApproval"/>. The client then notes the reason code on the operation
/// (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), the hooks are asked and the request goes on only when
/// every one of them allows it and confirms the code (<see cref="ApprovalDecision.Approve"/>); a hook that allows
/// without confirming it approves nothing and the request is refused with the reason code
/// <c>policy.approval-unconfirmed</c>,
/// and a container with no hook refuses it with the reason code <c>policy.approval-unavailable</c>. A later policy can still refuse the request.
/// </para>
/// <para>
/// <b>Several policies.</b> They are asked in registration order, and <b>all must allow</b>; the first denial wins and stops the chain. A policy that throws, or answers <see langword="null"/>, denies with the reason code
/// <c>policy.failed</c>, and what it threw is neither logged nor chained (it may quote the command).
/// </para>
/// <para>
/// <b>A denial</b> reaches the caller as a <see cref="DeviceUnsupportedException"/> (failure kind <see cref="NetTillerFailureKind.Unsupported"/>) whose message is fixed text with the reason code and nothing else: never the
/// command, the line or the pattern. A refusal by a policy happens before the pipeline, like the refusal of a malformed request, so it has no span and no filter or hook sees it; it is audited all the same: when an audit sink is registered, the client writes one
/// <see cref="AuditOutcome.Denied"/> event for the refused request (the reason code, the device, the actor and no command text) before the refusal reaches the caller, so the call that is refused is a faulted task and not a synchronous throw. A sink that fails never changes the refusal.
/// </para>
/// <para>
/// <b>The limit.</b> A policy covers what the filters cover, and no more: a caller-defined operation (<see cref="INetTillerClient.ExecuteAsync{T}"/>) and the commands that a caller sends on an open session
/// (<see cref="INetTillerDeviceClient.OpenAsync"/>) do not pass it, and neither do the lines that the engine adds itself (the commit, the save, the exit of a mode, the built-in command that enters configuration mode). The batch and configuration steps and activities of the product run inside
/// <see cref="INetTillerClient.ExecuteAsync{T}"/>, so they do not pass the policy either; the exact text of those paths is judged by an <see cref="ISessionWriteGate"/>, which sits in the session. A policy judges text; it is not an authorization system
/// (a device accepts abbreviations and aliases a pattern may not expect), so keep the authorization of the device (AAA, command sets) in force as well. A custom policy sees the configuration lines of
/// <see cref="DeviceOperationKind.SendConfig"/> exactly as the caller wrote them, and these can hold secrets: it must not log them.
/// </para>
/// </remarks>
public interface ICommandPolicy
{
	/// <summary>Judges the commands of a request.</summary>
	/// <param name="context">What is known about the request besides its commands: the client member that was called
	/// (<see cref="PolicyContext.Kind"/>), the resolved device (<see cref="PolicyContext.DeviceType"/>,
	/// <see cref="PolicyContext.Host"/>, <see cref="PolicyContext.Port"/>), the credential domain, the transport and the
	/// actor, which the caller asserts and NetTiller does not verify (<see cref="PolicyContext.Actor"/>). The same instance
	/// is given to every policy of the call; it is immutable.</param>
	/// <param name="commands">The commands or configuration lines of the call, in order: every one is a single line of printable text. The list is empty for a batch, or for a configuration send with no line and no configuration mode command of the caller. Do not change it.</param>
	/// <returns>The decision. A <see langword="null"/> decision is a denial.</returns>
	CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands);
}
