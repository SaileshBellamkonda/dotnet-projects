// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Extension methods on the NetTiller builder that select the replay protocol or the fake-device protocol as the session protocol of a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// Both verbs are flat verbs of the root builder and select on the session-protocol seam (<see cref="FeatureSeams.SESSION_PROTOCOL"/>), which is exclusive for each credential domain: the selection replaces the protocol the domain had, with its transport factory,
/// its descriptor and its secrets contributor, and a later selection of another protocol replaces this one. A builder with a service key selects for its key only, so a fleet that mixes protocols uses one credential domain for each protocol, and a domain
/// that selected nothing is refused with the fixed text of a domain without a protocol, whatever another domain selected. The options, validators and capability providers of a protocol that was selected before stay registered and are inert while it is not the protocol of the domain.
/// </para>
/// <para>
/// <b>The feature log.</b> The verb records the selection for the credential domain of the builder, with the key of the protocol (<see cref="ReplayProtocol.KEY"/> or <see cref="FakeDeviceProtocol.KEY"/>) as the key and the name of this assembly as the owner:
/// selected, or replaced (information) when the domain had a protocol.
/// </para>
/// <para>
/// <b>The transport.</b> The verbs register the descriptor of the protocol (<see cref="ReplayProtocol.Descriptor"/>, <see cref="FakeDeviceProtocol.Descriptor"/>) and a transport factory under its key. The factory of the replay protocol opens a <see cref="ReplayTransport"/> over the
/// recording that the <see cref="ReplayRecordings"/> directory of the container holds for the host of the call, on the <see cref="ManualTimeProvider"/> that is the <see cref="TimeProvider"/> of the container (a container with another clock, and a host without a recording, are refused at the
/// first connection); its verb registers that directory too, once for the container. The factory of the fake-device protocol opens a connection to the <see cref="InMemoryDevice"/> that the <see cref="InMemoryDevices"/> directory of the container holds for the host of the call, on the same clock;
/// its verb registers that directory too, once for the container.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .UseReplayProtocol()
///     .ConfigureDecorators(static decorators => decorators.AddRecording());
/// </code>
/// </example>
public static class TestProtocolBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Testing";

	/// <summary>Selects the replay protocol as the session protocol of the credential domain of the builder, in place of the protocol the domain had.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call registers <see cref="ReplayProtocol.Descriptor"/> and a transport factory named <see cref="ReplayProtocol.KEY"/> for the credential domain, replacing every factory, descriptor and secrets contributor of the domain, and records the selection. The
	/// port of a call is the port of the target, then <see cref="NetTillerOptions.Port"/>, then <see cref="ReplayProtocol.DEFAULT_PORT"/>. It also registers the <see cref="ReplayRecordings"/> directory as a singleton of the container, once however often a verb of this package is called and for whichever
	/// credential domains use it: the recordings are set on it. The container must have a <see cref="ManualTimeProvider"/> as its <see cref="TimeProvider"/>: the replay advances it while a session waits. The options, validators and capability providers of the protocol that the domain had stay
	/// registered and are inert.
	/// </remarks>
	public static INetTillerBuilder UseReplayProtocol(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? domain = builder.Name;
		builder.Services.TryAddSingleton<ReplayRecordings>();
		return builder.UseCustomProtocol(OWNER, ReplayProtocol.Descriptor, provider => new ReplayTransportFactory(provider.GetRequiredService<ReplayRecordings>(), provider, domain));
	}

	/// <summary>Selects the fake-device protocol as the session protocol of the credential domain of the builder, in place of the protocol the domain had.</summary>
	/// <param name="builder">The NetTiller builder returned by <c>AddNetTiller</c>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call registers <see cref="FakeDeviceProtocol.Descriptor"/> and a transport factory named <see cref="FakeDeviceProtocol.KEY"/> for the credential domain, replacing every factory, descriptor and secrets contributor of the domain, and records the selection. The
	/// port of a call is the port of the target, then <see cref="NetTillerOptions.Port"/>, then <see cref="FakeDeviceProtocol.DEFAULT_PORT"/>. It also registers the <see cref="InMemoryDevices"/> directory as a singleton of the container, once however often a verb of this package is called
	/// and for whichever credential domains use it. The container must have a <see cref="ManualTimeProvider"/> as its <see cref="TimeProvider"/>: the fake device advances it while a session waits. The options, validators and capability providers of the protocol that the domain had stay registered and are inert.
	/// </remarks>
	public static INetTillerBuilder UseFakeDeviceProtocol(this INetTillerBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.TryAddSingleton<InMemoryDevices>();
		return builder.UseCustomProtocol(OWNER, FakeDeviceProtocol.Descriptor, static provider => new FakeDeviceTransportFactory(provider.GetRequiredService<InMemoryDevices>()));
	}
}
