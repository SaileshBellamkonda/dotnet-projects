// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Extension methods on the decorators scope that add the recording decorator and the fault-injection decorator for the transport of a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureDecorators"/>. Both verbs add to the transport-decorator seam (<see cref="FeatureSeams.TRANSPORT_DECORATOR"/>), which is ordered: the decorators of a credential domain are to wrap the transport of its
/// protocol in the order they were added: the decorator that was added first is the outermost layer, so <c>AddRecording().AddFaultInjection(faults)</c> records the conversation that the faults left to the session, and <c>AddFaultInjection(faults).AddRecording()</c> records the conversation of the device as it was before the faults. A decorator belongs to the credential domain of the builder that opened the scope, and a verb that is called again for the same domain changes nothing and keeps the
/// position of its first call.
/// </para>
/// <para>
/// <b>Applied and recorded.</b> <see cref="AddRecording"/> puts a <see cref="RecordingTransport"/> in front of every transport that the session protocol of the domain opens, and <see cref="AddFaultInjection"/> puts a <see cref="FaultInjectingTransport"/> there. NetTiller.Core applies
/// no decorator to a transport, so each verb applies its own: it replaces the registration of the built-in session factory of the domain by one that is given wrapped transport factories, and records the decorator on the seam.
/// </para>
/// <para>
/// <b>The protocol is not touched.</b> A decorator declares no protocol of its own: the verbs register no transport factory, no <see cref="TransportDescriptor"/> and no secrets contributor, so the credential domain reports the descriptor of the protocol that the decorators are
/// for, with its key and its default port, unchanged, and a driver accepts that protocol by the login style it declares. The decorators belong to the credential domain and not to a protocol, so a protocol selected before or after them, with
/// <see cref="TestProtocolBuilderExtensions.UseReplayProtocol"/> or the verb of another package, is the one they wrap. Both verbs reach the transports through the registration of the built-in session factory of the domain and not through the factories of the
/// protocol, which a selection of a protocol removes.
/// </para>
/// <para>
/// <b>The feature log.</b> Each verb records an addition for the credential domain of the builder, with its decorator key as the key and the name of this assembly as the owner. A key that another package added is not added again and is reported as a problem.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseFakeDeviceProtocol()
///     .ConfigureDecorators(static decorators => decorators.AddRecording().AddFaultInjection(FaultPlan.Empty.DropAfter("commit")));
/// </code>
/// </example>
public static class TransportDecoratorBuilderExtensions
{
	/// <summary>The key under which the recording decorator is recorded in the feature log.</summary>
	internal const string RECORDING_KEY = "recording";

	/// <summary>The key under which the fault-injection decorator is recorded in the feature log.</summary>
	internal const string FAULT_INJECTION_KEY = "fault-injection";

	/// <summary>Records the recording decorator on the transport-decorator seam of the credential domain of the builder, once, and puts a <see cref="RecordingTransport"/> in front of every transport of the domain.</summary>
	/// <param name="builder">The decorators scope.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The decorator is recorded after the decorators that were recorded before it, and a second call for the same credential domain changes nothing: the transports are wrapped once. The verb declares no protocol: the descriptor, key and default port of the protocol that the
	/// decorator is for are the ones the domain reports, and the protocol can be selected before or after the verb.
	/// </para>
	/// <para>
	/// <b>What it replaces.</b> The registration of the built-in <see cref="IDeviceSessionFactory"/> of the domain is replaced, in place, by one that creates the same factory over transport factories that are wrapped (see <see cref="RecordingTransport"/> for what is recorded and
	/// how it is masked). A host that selects another session factory after the verb (<c>UseSessionFactory</c>) replaces it, and the transports of the domain are then not recorded; a session factory that was selected before the verb cannot be wrapped, and the verb records a problem
	/// on the seam instead. A keyed domain that has no session factory of its own and shares the one of the default domain is recorded by the decorator of the default domain, not by its own.
	/// </para>
	/// <para>
	/// <b>Where it writes.</b> The recording goes to the <c>recordings</c> folder of <see cref="NetTillerOptions.SessionLogDirectory"/> of the domain; a domain without the directory refuses its connections with a fixed message.
	/// </para>
	/// <para>
	/// <b>Not with redacted output.</b> A recording holds the text as the device printed it. A domain with <see cref="NetTillerOptions.RedactCommandOutput"/> on and a directory is refused when its options are validated, and its connections are refused by the recording too.
	/// </para>
	/// <para>
	/// <b>What it hides.</b> A recorded transport offers the transport, abort and connection-details interfaces of the wrapped one and no other: the capabilities that a protocol package reaches through an interface of its own transport (the exec and SFTP channels of
	/// the SSH package) are not offered while the domain is recorded.
	/// </para>
	/// <para>
	/// <b>Limits.</b> (1) The enable secret of a credential that belongs to one target (<see cref="DeviceCredentials.PrivilegedModeSecret"/>) is neither on the transport request nor in the options, so it is recorded as it was typed. (2) A secret of fewer than three characters is never masked, and a
	/// secret of three to seven characters inside a longer word can survive, so the refusal of a recording fires only for a surviving secret that the masker recognises. (3) A recorded SSH domain loses the SCP and exec channels, because the SSH package asks the transport of a session for an internal
	/// interface that the recorder cannot offer, while the descriptor of the protocol still advertises the file channel. (4) A later <c>UseSessionFactory</c> replaces the registration that this verb replaced, so the transports are no longer recorded while the feature log still lists the
	/// decorator. (5) A credential domain that has no <see cref="NetTillerOptions.SessionLogDirectory"/> refuses its connections at the first one and not at the start of the host, and its recordings are in the <c>recordings</c> folder of that directory, beside the session transcripts. A session
	/// factory that never takes its transport factories from the container (a keyed domain that shares the factory of the default domain, or a host factory that builds its own) fails the creation of the session factory with a fixed message instead of going unrecorded.
	/// </para>
	/// </remarks>
	public static IDecoratorsBuilder AddRecording(this IDecoratorsBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, TestProtocolBuilderExtensions.OWNER, FeatureSeams.TRANSPORT_DECORATOR, RECORDING_KEY, FeatureScope.Domain))
		{
			RecordingTransportFactory.Apply(builder);
		}

		return builder;
	}

	/// <summary>Records the fault-injection decorator on the transport-decorator seam of the credential domain of the builder, once, and puts a <see cref="FaultInjectingTransport"/> in front of every transport of the domain.</summary>
	/// <param name="builder">The decorators scope.</param>
	/// <param name="faults">The faults to put into every connection of the domain.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="faults"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The decorator is recorded after the decorators that were recorded before it, and a second call for the same credential domain changes nothing, whatever the faults of the second call are: the first call keeps its position and its faults, and the transports are wrapped once.
	/// The decorator that was added first is the outermost layer, so the order of the calls with <see cref="AddRecording"/> says which of the two sees the conversation as the faults left it. The verb declares no protocol: the descriptor, key and default port of the protocol that the
	/// decorator is for are the ones the domain reports.
	/// </para>
	/// <para>
	/// <b>What it replaces.</b> Like <see cref="AddRecording"/>, the verb replaces the registration of the built-in <see cref="IDeviceSessionFactory"/> of the domain, in place, by one that creates the same factory over wrapped transport factories. A host that selects another session
	/// factory after the verb (<c>UseSessionFactory</c>) replaces it, and the faults are then not injected; a session factory that was selected before the verb cannot be wrapped, and the verb records a problem on the seam instead.
	/// </para>
	/// <para>
	/// <b>The clock.</b> The container of the host must have a <see cref="ManualTimeProvider"/> as its <see cref="TimeProvider"/>: a connection on any other clock is refused with a fixed message.
	/// </para>
	/// <para>
	/// <b>What it hides.</b> A faulted transport offers the transport, abort and connection-details interfaces of the wrapped one and no other, so the capabilities that a protocol package reaches through an interface of its own transport (the exec and SFTP channels of the SSH
	/// package) are not offered while the domain is faulted.
	/// </para>
	/// <para>
	/// <b>What a fault can reach.</b> A fault acts on the text that the wrapped transport has made readable when the write of its line returns, which is every answer of the transports of this package (the in-memory device, the replay and scripted devices). A transport whose answer
	/// is made readable later, on another thread, gets no delay, split prompt or flood for that text: it passes through unchanged. A drop before or after a write, and the expired password, do not depend on when the answer arrives.
	/// </para>
	/// </remarks>
	public static IDecoratorsBuilder AddFaultInjection(this IDecoratorsBuilder builder, FaultPlan faults)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(faults);

		if (FeatureOperations.Add(builder, TestProtocolBuilderExtensions.OWNER, FeatureSeams.TRANSPORT_DECORATOR, FAULT_INJECTION_KEY, FeatureScope.Domain))
		{
			FaultInjectingTransportFactory.Apply(builder, faults);
		}

		return builder;
	}
}
