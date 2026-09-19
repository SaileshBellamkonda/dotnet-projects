// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Extension methods on the governance scope that add the policy engine to the governance of a container, change its options and remove it again.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureGovernance"/>. The engine is an item of the governance seam (<see cref="FeatureSeams.GOVERNANCE"/>), which holds several items and runs them in the order they were added. Governance belongs to the
/// whole container, not to a credential domain: the engine applies to every domain, whichever builder the verb was called from, and a call from a keyed builder is recorded in the feature log (<see cref="FeatureCatalog"/>) as information that says so, not as a problem.
/// </para>
/// <para>
/// <b>What the engine does.</b> It decides by the rules of <see cref="PolicyEngineOptions.Rules"/>: by the role of the actor, the base device type, the site (a pattern over the host) and the operation of the call and by patterns over the commands, a request is allowed, denied, or
/// allowed only after approval (see <see cref="PolicyRule"/>). One engine is two things in the container, a command policy (<see cref="ICommandPolicy"/>) that judges the commands of a request at the preflight of the client, with the context of the call, and a session write gate
/// (<see cref="ISessionWriteGate"/>) that judges the exact text of every write that a session makes for its caller, so the commands of a caller-defined operation, which the preflight never sees, are judged by the same rules. A policy and a gate that the host registered itself, or that
/// the core registered for it, are asked in the order they were registered, together with these, and every one must allow. A container that does not use the engine is not changed: the reference policy of the core (<see cref="GovernanceBuilderExtensions"/>) stays what it was.
/// </para>
/// <para>
/// <b>A request for approval</b> reaches the approval hooks of the container (<see cref="IApprovalHook"/>): a rule with the effect <see cref="PolicyEffect.RequireApproval"/> does not refuse the request, it notes the reason code on the operation
/// (<see cref="DeviceOperationContext.ApprovalReasonCodes"/>) and the hooks, which are asked next, decide. The request goes on only when every hook allows it and confirms the code (<see cref="ApprovalDecision.Approve"/>): a hook that allows without confirming it approves nothing, so an
/// allow-all hook does not approve, and the request is refused with the reason code <c>policy.approval-unconfirmed</c>; it is refused with <c>policy.approval-unavailable</c> when the container has no hook. A request whose commands need approval under different codes is refused with the reason code
/// <c>policy.approval-mixed</c>: a hook may approve a set of codes, but the engine answers one code per call, and the commands of a batch are judged one by one, so the request is refused up front and no command of the batch runs before another is refused in the middle of it. The engine does not ask anyone itself. The write gate cannot ask: it allows a write that a rule sends for approval only when the code of that write's rule is among the approved codes of the call
/// (<see cref="PolicyContext.ApprovedReasonCodes"/>), and refuses it with the reason code <c>policy.approval-not-granted</c> otherwise. A write that a rule sends for approval is therefore always refused on the paths where no policy asked first: the commands of a caller-defined operation
/// (<see cref="INetTillerClient.ExecuteAsync{T}"/>), which stands for a step of a product, the commands of a session that was opened by hand, and an upload, for which the gate is asked before the hooks.
/// </para>
/// <para>
/// <b>Precedence.</b> Of the rules that a request meets, a denial wins over a request for approval, which wins over an allowance, whatever the number of conditions each rule has: an allowance never lifts a denial, and the exceptions to a denial cannot be written (the owner may choose a specificity
/// override later). The number of kinds of condition of a rule only picks the reason code among the rules of the winning effect. A request that no rule meets gets <see cref="PolicyEngineOptions.DefaultEffect"/>, an allowance by default, so an engine that has only rules that allow changes nothing; set it to
/// <see cref="PolicyEffect.Deny"/> to run the engine as a list of what is allowed, which then refuses every write that no rule allows, the save, the comment of a commit and the text of an upload included. A rule on a role never applies to an anonymous caller, and a rule on an operation guards that operation only,
/// so the same text sent through another operation is not guarded by it; an operation of TransferFile, Execute or Open is judged at the gate only, and TestConnection and DetectDeviceType are never judged. Patterns are unanchored searches (use <c>^</c> and <c>$</c> to match the whole text), and a device type with a
/// protocol suffix, or one that is mistyped, makes a rule that never matches.
/// </para>
/// <para>
/// <b>The registrations of the project</b> (the options, their binding, their validation when the host starts, their validator, the compiled rules and the policy and the gate) are made once, by the first call, and are recorded in the service collection (<see cref="EngineRegistrations"/>),
/// so a second call changes nothing and the verb that removes the engine takes out exactly them, and the registrations that other packages made stay.
/// </para>
/// </remarks>
public static class PolicyEngineBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Governance.PolicyEngine";

	/// <summary>The key under which the engine is recorded in the feature log.</summary>
	internal const string POLICY_ENGINE_KEY = "policy-engine";

	/// <summary>The configuration section the options of the engine are bound from.</summary>
	internal const string SECTION_PATH = "NetTiller:Governance:PolicyEngine";

	/// <summary>Adds the policy engine to the governance of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The engine is recorded once for the whole container, under the owner of this package (the full name of its assembly), and a second call changes nothing: the registrations are made by the first call only. A call from a keyed builder records
	/// information that the engine applies to every credential domain. When another package already holds the key of the engine, the call is a problem of the feature log that names this package, and it registers nothing.
	/// </para>
	/// <para>
	/// <b>Options.</b> The options (<see cref="PolicyEngineOptions"/>) are the options without a name. They are bound from the section <c>NetTiller:Governance:PolicyEngine</c>, so the container must provide <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does), and
	/// <see cref="UpdatePolicyEngine"/> changes them from code. They are validated when the host starts, and when the engine is first used if the host does not start: an invalid value, or a rule or a pattern that is not valid, fails with a message that names the option, or the rule and the pattern by position, and
	/// never quotes a value or a pattern.
	/// </para>
	/// <para>
	/// <b>Position.</b> The policy and the gate of the engine are registered where this call is made, so they are asked after those that were added before and before those that are added later. The engine has no priority of its own.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddPolicyEngine(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, OWNER, FeatureSeams.GOVERNANCE, POLICY_ENGINE_KEY, FeatureScope.Container))
		{
			RegisterEngine(builder.Services);
		}

		return builder;
	}

	/// <summary>Removes the policy engine from the governance of the container.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The registrations that <see cref="AddPolicyEngine"/> and <see cref="UpdatePolicyEngine"/> made are removed, and no other: the policies, the gates, the hooks and the options of other packages stay, and so do the registrations that the host made itself. The engine is then
	/// recorded as removed in the feature log, and can be added again. Removing an engine that is not there is information, not a problem. A call from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder RemovePolicyEngine(this IGovernanceBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// The registrations go first, whatever the log holds; the log then says whether the engine was in force.
		UnregisterEngine(builder.Services);
		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.GOVERNANCE, POLICY_ENGINE_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Changes the options of the policy engine.</summary>
	/// <param name="builder">The governance scope.</param>
	/// <param name="configure">The change; it receives the <see cref="PolicyEngineOptions"/> of the container.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>Scope: the container.</b> The change is applied like every other configuration of the options, after the values of the configuration section and after the changes that were registered before it, and the options are read once, when the engine is first used; a call after that is not seen. An
	/// invalid value fails the validation of the options, as it does when it comes from the configuration. The call is recorded as an update of the engine, and it is a problem of the feature log when the engine has not been added: the change is then not made, because nothing would read it. A call
	/// from a keyed builder is information that it applies to every credential domain.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder UpdatePolicyEngine(this IGovernanceBuilder builder, Action<PolicyEngineOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		if (FeatureOperations.Update(builder, OWNER, FeatureSeams.GOVERNANCE, POLICY_ENGINE_KEY, FeatureScope.Container))
		{
			ConfigureOptions(builder.Services, configure);
		}

		return builder;
	}

	/// <summary>Registers the options of the engine, their binding to the configuration section, their validation when the host starts, their validator, the compiled rules, and the policy and the gate of the engine, once: a call that finds the record of an earlier call registers nothing.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void RegisterEngine(IServiceCollection services)
	{
		if (FindRegistrations(services) is not null)
		{
			return;
		}

		int start = services.Count;
		_ = services.AddOptions<PolicyEngineOptions>().BindConfiguration(SECTION_PATH).ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PolicyEngineOptions>, PolicyEngineOptionsValidator>());
		services.AddSingleton(static provider => PolicyRuleSet.Create(provider.GetRequiredService<IOptions<PolicyEngineOptions>>().Value));
		services.AddSingleton<ICommandPolicy, PolicyEngineCommandPolicy>();
		services.AddSingleton<ISessionWriteGate, PolicyEngineWriteGate>();

		EngineRegistrations registrations = new();
		Record(services, start, registrations);
		services.AddSingleton(registrations);
	}

	/// <summary>Removes the registrations that <see cref="RegisterEngine"/> and <see cref="ConfigureOptions"/> made and the record of them, and nothing else.</summary>
	/// <param name="services">The service collection of the container.</param>
	internal static void UnregisterEngine(IServiceCollection services)
	{
		if (FindRegistrations(services) is not { } registrations)
		{
			return;
		}

		foreach (ServiceDescriptor descriptor in registrations.Descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(EngineRegistrations)));
	}

	// The change is registered after what the engine registered, and recorded with it when there is a record to add it to.
	private static void ConfigureOptions(IServiceCollection services, Action<PolicyEngineOptions> configure)
	{
		int start = services.Count;
		_ = services.Configure(configure);
		if (FindRegistrations(services) is { } registrations)
		{
			Record(services, start, registrations);
		}
	}

	// What the registrations added to the collection after position start, except the registrations that every package shares and registers once: the open generic services of the options and the startup validator.
	private static void Record(IServiceCollection services, int start, EngineRegistrations registrations)
	{
		for (int index = start; index < services.Count; index++)
		{
			ServiceDescriptor descriptor = services[index];
			if (!descriptor.ServiceType.IsGenericTypeDefinition && descriptor.ServiceType != typeof(IStartupValidator))
			{
				registrations.Descriptors.Add(descriptor);
			}
		}
	}

	private static EngineRegistrations? FindRegistrations(IServiceCollection services) =>
		services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(EngineRegistrations))?.ImplementationInstance as EngineRegistrations;
}
