// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The verbs of the sample on the scope builders: a host opens a scope with <c>ConfigureObservability</c> or <c>ConfigureGovernance</c> and calls the verbs it wants inside it. Every verb here is plain registration of a public
/// service, so it needs nothing of the root builder.
/// </summary>
/// <remarks>
/// <para>
/// A scope builder carries the services and the service key of the builder that opened it. A verb keeps to the rules of the family: it checks its arguments, claims its item once (calling it again changes nothing and records
/// nothing), registers what the item needs, records itself with <see cref="SampleNames.OWNER"/> through the public helper <see cref="FeatureRecording.RecordFeature{TBuilder}"/>, and returns the scope builder it was called on.
/// The transcript sink belongs to a credential domain: a sink of the default builder is shared by every domain and a sink of a keyed builder serves that domain only, and each is claimed for its own builder. The audit sink, the
/// approval hook and the command policy belong to the whole container, as the sinks, hooks and policies of the product are shared by every domain, so one that is added from the builder of a credential domain applies to
/// every domain and says so as information.
/// </para>
/// <para>
/// The session write gate and the connection guard are different: the core has verbs for them (<c>AddSessionWriteGate</c> and <c>AddConnectionGuard</c>), which register the item once by its type, record it under the owner of the
/// core, and say as information that it applies to every domain. The verbs of the sample call them, as <see cref="SampleBuilderExtensions.AddSampleEnvironmentSecrets"/> calls the core verb of the secret decoders, and add
/// no record of their own.
/// </para>
/// <list type="table">
/// <listheader><term>Verb</term><description>What it registers</description></listheader>
/// <item><term><see cref="AddSampleTranscriptSink"/></term><description>A transcript sink that keeps the sessions in memory.</description></item>
/// <item><term><see cref="AddSampleAuditSink"/></term><description>An audit sink that keeps the events in memory.</description></item>
/// <item><term><see cref="AddSampleApprovalHook"/></term><description>An approval hook that allows every operation and records its kind.</description></item>
/// <item><term><see cref="AddSampleCommandPolicy"/></term><description>A command policy that refuses the one command the loopback device does not support.</description></item>
/// <item><term><see cref="AddSampleWriteGate"/></term><description>A session write gate that refuses a list of dangerous commands on every session, including the ones a caller holds.</description></item>
/// <item><term><see cref="AddSampleConnectionGuard"/></term><description>A connection guard that stops asking a device that refused the same credentials several times in a row.</description></item>
/// </list>
/// </remarks>
public static class SampleScopeBuilderExtensions
{
	/// <summary>
	/// Adds a transcript sink to the credential domain of the scope. A sink of the default builder is shared by every domain, and a sink of a keyed builder belongs to that domain only; the verb claims the item for its own
	/// builder, so the same sink is not added twice.
	/// </summary>
	/// <param name="scope">The observability scope builder.</param>
	/// <param name="sink">The sink that keeps the sessions; the container does not dispose it.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	public static IObservabilityBuilder AddSampleTranscriptSink(this IObservabilityBuilder scope, RecordingTranscriptSink sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(sink);

		ServiceDescriptor registration = scope.Name is null
			? ServiceDescriptor.Singleton<ISessionTranscriptSink>(sink)
			: ServiceDescriptor.KeyedSingleton<ISessionTranscriptSink>(scope.Name, sink);
		_ = SampleFeatures.TryClaim(scope, FeatureSeams.TRANSCRIPT_SINK, SampleNames.TRANSCRIPT_SINK_KEY, FeatureScope.Domain, registration);
		return scope;
	}

	/// <summary>Adds the audit sink. Audit sinks are shared by every credential domain, and each event says which domain it came from.</summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <param name="sink">The sink that keeps the events; the container does not dispose it.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="sink"/> is <see langword="null"/>.</exception>
	public static IGovernanceBuilder AddSampleAuditSink(this IGovernanceBuilder scope, RecordingAuditSink sink)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(sink);

		_ = SampleFeatures.TryClaim(scope, FeatureSeams.GOVERNANCE, SampleNames.AUDIT_SINK_KEY, FeatureScope.Container, ServiceDescriptor.Singleton<IAuditSink>(sink));
		return scope;
	}

	/// <summary>Adds the approval hook. The hooks are asked in registration order and all must allow; a hook that denies, throws or does not answer in time refuses the operation.</summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <param name="hook">The hook that records the kind of every operation it is asked about; the container does not dispose it.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="hook"/> is <see langword="null"/>.</exception>
	public static IGovernanceBuilder AddSampleApprovalHook(this IGovernanceBuilder scope, RecordingApprovalHook hook)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentNullException.ThrowIfNull(hook);

		_ = SampleFeatures.TryClaim(scope, FeatureSeams.GOVERNANCE, SampleNames.APPROVAL_HOOK_KEY, FeatureScope.Container, ServiceDescriptor.Singleton<IApprovalHook>(hook));
		return scope;
	}

	/// <summary>
	/// Adds a command policy that denies <c>reload</c>. The policy is asked before the operation starts, so a refused request is not seen by the hook, the audit sink or the transcript sink, and nothing is sent to the
	/// device. The policies are all asked and all must allow.
	/// </summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	public static IGovernanceBuilder AddSampleCommandPolicy(this IGovernanceBuilder scope)
	{
		ArgumentNullException.ThrowIfNull(scope);

		_ = SampleFeatures.TryClaim(scope, FeatureSeams.GOVERNANCE, SampleNames.COMMAND_POLICY_KEY, FeatureScope.Container, ServiceDescriptor.Singleton<ICommandPolicy>(new LoopbackCommandPolicy()));
		return scope;
	}

	/// <summary>
	/// Adds the session write gate of the sample, which refuses the text of a dangerous command (see <see cref="LoopbackWriteGate"/>) on every session of every credential domain. The gate is asked inside the session, so it also covers
	/// what the policy of the sample cannot: the commands that a caller sends on a session it holds. The gates are all asked, in registration order, and all must allow.
	/// </summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The core verb <c>AddSessionWriteGate</c> registers the gate once by its type and records it in the feature log, so this verb adds no record of its own, and calling it again changes nothing.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddSampleWriteGate(this IGovernanceBuilder scope)
	{
		ArgumentNullException.ThrowIfNull(scope);
		FeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return scope.AddSessionWriteGate<LoopbackWriteGate>();
	}

	/// <summary>
	/// Adds the connection guard of the sample, which refuses further attempts to connect to a device that refused the same credentials several times in a row (see <see cref="LoopbackConnectionGuard"/>). The guard is asked by the
	/// client before every attempt, in every credential domain, and a refusal opens no connection. The guards are all asked, in registration order, and all must allow.
	/// </summary>
	/// <param name="scope">The governance scope builder.</param>
	/// <returns>The same <paramref name="scope"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The core verb <c>AddConnectionGuard</c> registers the guard once by its type and records it in the feature log, so this verb adds no record of its own, and calling it again changes nothing. A host that wants to end a lock
	/// before the credentials change reads the guard back from the container (<c>GetServices&lt;IConnectionGuard&gt;()</c>) and calls <see cref="LoopbackConnectionGuard.Reset"/>.
	/// </para>
	/// </remarks>
	public static IGovernanceBuilder AddSampleConnectionGuard(this IGovernanceBuilder scope)
	{
		ArgumentNullException.ThrowIfNull(scope);
		FeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return scope.AddConnectionGuard<LoopbackConnectionGuard>();
	}
}
