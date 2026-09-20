// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="ICommandPolicy"/> supplies to <see cref="CommandPolicyContractScenarios"/>: the policy and the commands it allows and refuses.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the policy side of the seam only: what a policy answers for the commands of a request. What the client does with a policy that throws or answers <see langword="null"/> (the request is denied with the
/// reason code <c>policy.failed</c>), the order of several policies and the audit of a refusal belong to the client, which has its own tests.
/// </para>
/// <para>
/// A policy judges the text of the commands and may judge what the context says of the request, so the scenarios ask with the context of a call that sends commands: the device type <c>cisco_ios</c>, no credential domain and no actor,
/// for each of the kinds that carry commands of a caller. A policy that judges the device type or the kind states the commands it allows and refuses for that case. Every command of a list is a single line of printable text, and
/// no command of the lists is part of a reason code of the policy, so that a refusal that quotes its reason code is not taken for one that quotes the command.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it.
/// </para>
/// </remarks>
public interface ICommandPolicyContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the policy.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	CommandPolicyContractCapabilities Capabilities { get; }

	/// <summary>Gets the policy under test, as the package registers it.</summary>
	/// <value>The policy; it is shared by every call of the scenario, as the container shares it.</value>
	ICommandPolicy Policy { get; }

	/// <summary>Gets commands that the policy allows.</summary>
	/// <value>At least one command; a command that the policy allows is allowed whatever it is asked together with and at whatever position of the list.</value>
	IReadOnlyList<string> Allowed { get; }

	/// <summary>Gets commands that the policy refuses.</summary>
	/// <value>At least one command, of three characters or more; every one is refused whatever it is asked together with and at whatever position of the list.</value>
	IReadOnlyList<string> Denied { get; }
}
