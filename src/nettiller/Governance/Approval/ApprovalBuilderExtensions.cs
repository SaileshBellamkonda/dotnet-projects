// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// Extension methods on the governance scope that add a callback approval to the governance of a container and remove it.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The callback approval is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), which holds several items and runs them in the order they
/// were added. Governance belongs to the whole container, not to a credential domain: the approval applies to every domain, whichever builder the verb was called from, and a call from a keyed builder is recorded in the feature log
/// (<see cref="FeatureCatalog"/>) as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>Key.</b> The approval is recorded under one fixed key, <c>callback-approval</c>, not one key for each callback: a callback is a function without a type of its own to key it by, and a fixed key is what lets a verb remove it without being
/// given the callback again. A container therefore holds one callback approval; a host that needs several callbacks combines them in the one it adds. The key belongs to this package: the approval hooks that NetTiller.Core adds are recorded
/// under keys of their own, so removing one of them never removes this approval, and removing this approval never removes one of them.
/// </para>
/// <para>
/// <b>What the verbs do.</b> <see cref="AddCallbackApproval"/> turns the callback (<see cref="ApprovalCallback"/>) into an approval hook (<see cref="IApprovalHook"/>) and registers it, so the client asks the callback before every operation of every credential domain, in the
/// position that the hook has among the hooks of the container: the hooks are asked in the order in which they were registered. <see cref="RemoveCallbackApproval"/> takes the hook out again. The package registers nothing else, has no options and reads no configuration.
/// </para>
/// <para>
/// <b>The code is approved, not the text.</b> When a command policy asks for approval, the reason codes under which it asked are on the operation (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>), and the request goes on only when every approval hook of the container allows it and
/// confirms every code, by answering <see cref="ApprovalDecision.Approve"/> (<see cref="ApprovalDecision.ApprovedReasonCodes"/>). The hook of this package confirms exactly the codes that were asked and that the callback listed in its answer, and a callback that only allows (<see cref="ApprovalDecision.Allow"/>)
/// confirms nothing: a request that a policy sent for approval is then refused with the reason code <c>policy.approval-unconfirmed</c>, and no answer of a simple yes can become an approval of every code that was asked. The approval hooks of the client see only the number of commands of a call, never
/// the commands, so the approval binds the reason code and not the text that is sent. NetTiller.Core asks a hook once for a caller-defined operation (as the kind <see cref="DeviceOperationKind.Execute"/> with no command counted) and not at all for work on a session that was opened by hand, and a
/// write that a policy sends for approval on the Execute, open-session, step and upload paths is refused by the session write gate before any hook confirms a code, so a callback cannot approve it.
/// </para>
/// <para>
/// <b>Every hook must confirm.</b> A code is approved only when every hook of the container confirmed it, so a hook of another package that allows without confirming (an allow-all hook) blocks the approval, whether it was added before or after this one, and the request is refused with the reason
/// code <c>policy.approval-unconfirmed</c> although the callback listed the code. A hook that denies stops the chain in registration order: the callback is not asked when that hook comes first.
/// </para>
/// <para>
/// <b>Fail closed.</b> A callback that throws, answers nothing, cancels itself or does not return within <see cref="NetTillerOptions.ApprovalTimeout"/> refuses the operation with the reason code <c>approval.failed</c> or <c>approval.timeout</c> and a fixed message that never holds what the callback threw.
/// <see cref="NetTillerOptions.ApprovalTimeout"/> is an option of NetTiller.Core, not of this package, and it is the option of the credential domain of the call, 30 seconds by default. The reason code of a denial that the callback returns itself reaches the caller in the message of the exception and the
/// audit record of the denial; a reason code is at most 64 lowercase letters and digits with single separators and no white space, so it cannot carry free text or a secret, but the author of a callback must know that it is shown.
/// </para>
/// <para>
/// <b>Registration.</b> The hook is registered directly in the service collection, as an instance of an internal type, and not with the verb of NetTiller.Core that adds a hook: that verb records the hook in the feature log under the owner of the core, and this package writes no record but its own. The
/// removal finds the hook by that type, which no other package can create, so it takes out the hook of this package and no other registration, whatever the other packages registered before or after.
/// </para>
/// </remarks>
public static class ApprovalBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Governance.Approval";

	/// <summary>The key under which the callback approval is recorded in the feature log.</summary>
	internal const string CALLBACK_APPROVAL_KEY = "callback-approval";

	/// <summary>The fixed text of the problem that a second call with another callback records: it names no callback and no value.</summary>
	internal const string ANOTHER_CALLBACK_TEXT = "A callback approval is already in force with another callback: the callback of this call is not used and the first one stays in force. Remove the approval first to replace its callback.";

	/// <summary>Adds the callback approval to the governance of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="callback">The callback that decides; see <see cref="ApprovalCallback"/> for what it is given and what its answer means.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The approval is recorded once for the whole container, under the owner of this package (the full name of its assembly). A call from a keyed builder records information that the approval applies to every credential domain. When another package already holds the key
	/// of the approval, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </para>
	/// <para>
	/// <b>A second call.</b> The callback of the first call stays in force; a callback is never replaced, because a host that added a permissive callback and then a strict one would otherwise believe that the strict one decides. A second call with the same callback (the same method on the same
	/// target, compared as delegates and never by reading the method or the target) changes nothing and says nothing. A second call with another callback, from the builder of any credential domain, is a problem of the feature log with a fixed text that names no callback and no value: an open problem
	/// fails the start of a host and keeps the clients of NetTiller from being created, so nothing runs with a callback that is not in force. The information that the approval applies to every domain is recorded for the first call only. <see cref="RemoveCallbackApproval"/> takes the first callback out, and the next call then puts its callback in force.
	/// </para>
	/// <para>
	/// <b>The hook.</b> The call registers one approval hook over the callback, a singleton at the position of the call among the hooks of the container, so it is asked after the hooks registered before it and before those registered later. The reason codes it confirms, the codes that every hook of the
	/// container has to confirm and the fixed codes of a failure are described in the remarks of the class. The callback is asked for every kind of operation, reads included, and is shared by all callers, so it must be safe for concurrent calls.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddCallbackApproval(this IGovernanceBuilder builder, ApprovalCallback callback)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(callback);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, CALLBACK_APPROVAL_KEY, FeatureScope.Container))
		{
			// A hook that an earlier call left behind, because the log was changed without this verb, goes first: the hook in force is always the one of this call.
			UnregisterHook(builder.Services);
			_ = builder.Services.AddSingleton<IApprovalHook>(new CallbackApprovalHook(callback));
		}
		else if (FindHook(builder.Services) is { } inForce && !inForce.Uses(callback))
		{
			// The first callback stays in force, and the host is told by a problem, which fails its start, that this one is not used.
			_ = builder.RecordFinding(FeatureSeams.GOVERNANCE, CALLBACK_APPROVAL_KEY, FeatureSeverity.Problem, ANOTHER_CALLBACK_TEXT, OWNER);
		}

		return builder;
	}

	/// <summary>Removes the callback approval from the governance of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The hook that <see cref="AddCallbackApproval"/> registered is removed, and no other registration: the hooks, the policies, the gates and the options of other packages stay, in their order, and so do the registrations that the host made itself. The approval is
	/// then recorded as removed in the feature log, and can be added again with the same or another callback. The removal belongs to the whole container: a call from a keyed builder records information that it applies to every credential domain. The package that records the removal is the actor, and any
	/// package may remove the approval, whichever package added it. When there is no approval in force the call records information that says so, never a problem; the hook is taken out first, whatever the log holds.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemoveCallbackApproval(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The hook goes first, whatever the log holds; the log then says whether the approval was in force.
		UnregisterHook(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, CALLBACK_APPROVAL_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Removes the approval hooks of this package from the collection, which are the registrations of <see cref="IApprovalHook"/> that hold an instance of <see cref="CallbackApprovalHook"/>, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterHook(IServiceCollection services)
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (HookOf(services[index]) is not null)
			{
				services.RemoveAt(index);
			}
		}
	}

	/// <summary>Finds the approval hook of this package in the collection.</summary>
	/// <param name="services">The service collection of the container.</param>
	/// <returns>The first hook of this package, or <see langword="null"/> when the collection holds none.</returns>
	private static CallbackApprovalHook? FindHook(IServiceCollection services)
	{
		foreach (ServiceDescriptor descriptor in services)
		{
			if (HookOf(descriptor) is { } hook)
			{
				return hook;
			}
		}

		return null;
	}

	// The hook that a registration holds when it is a registration of this package: an instance of the internal hook type, which no other package can create, registered for the approval hooks without a service key.
	private static CallbackApprovalHook? HookOf(ServiceDescriptor descriptor) =>
		descriptor.ServiceType == typeof(IApprovalHook) && !descriptor.IsKeyedService ? descriptor.ImplementationInstance as CallbackApprovalHook : null;
}
