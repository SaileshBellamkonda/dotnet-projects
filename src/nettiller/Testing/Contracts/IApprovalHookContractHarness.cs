// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IApprovalHook"/> supplies to <see cref="ApprovalHookContractScenarios"/>: the hook and the operations it allows and refuses.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the hook side of the seam only: what a hook answers for the operations it is asked about. What the client does with a hook that throws, answers <see langword="null"/>, is cancelled or is too slow (the
/// operation is denied, with the reason code <c>approval.failed</c> or <c>approval.timeout</c>), the order of several hooks and the audit of a denial belong to the client, which has its own tests.
/// </para>
/// <para>
/// A hook decides on what the context of an operation holds (see <see cref="DeviceOperationContext"/>). The harness lists contexts the hook allows and contexts it refuses; the scenarios also ask the hook about an operation of every
/// <see cref="DeviceOperationKind"/>, built with the host <c>approval-host.example.net</c>, the port 22, the device type <c>linux</c> and no credential domain, device key or actor, and only check that the hook answers.
/// The values of a refused context (host, identity, device key, credential domain, actor) are texts that a reason code does not contain by chance, so that a reason code that quotes one of them is not taken for one that does not.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a service or a connection of its own.
/// </para>
/// </remarks>
public interface IApprovalHookContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the hook.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	ApprovalHookContractCapabilities Capabilities { get; }

	/// <summary>Gets the hook under test, as the package registers it.</summary>
	/// <value>The hook; it is shared by every call of the scenario, as the container shares it.</value>
	IApprovalHook Hook { get; }

	/// <summary>Gets operations that the hook allows.</summary>
	/// <value>At least one context; a hook that allows an operation allows it whatever it is asked together with.</value>
	IReadOnlyList<DeviceOperationContext> Allowed { get; }

	/// <summary>Gets operations that the hook refuses.</summary>
	/// <value>At least one context, whose host, identity and, when given, device key, credential domain and actor are texts of three characters or more; every one is refused whatever it is asked together with.</value>
	IReadOnlyList<DeviceOperationContext> Denied { get; }
}
