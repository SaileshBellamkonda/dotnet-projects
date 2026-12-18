// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport factory that puts a <see cref="FaultInjectingTransport"/> in front of every transport that the factory of the session protocol opens, and the part of the fault-injection verb that applies it to a credential domain.
/// </summary>
/// <remarks>
/// <para>
/// <b>A decorator, not a protocol.</b> The factory is named by the factory it wraps, so the transport factory that the session protocol of the domain registered is still found by the key of its protocol, and it registers nothing: the descriptor of the protocol, its default port
/// and its secrets contributors are the ones the protocol registered, and the request goes to the wrapped factory as it came.
/// </para>
/// <para>
/// <b>How it is applied.</b> The way the recording decorator is applied (see <see cref="RecordingTransport"/>): <see cref="Apply"/> leaves the registrations of the protocol alone and replaces the registration of the session factory of the domain, which must be a factory
/// registration (the built-in one is), by one that runs the original factory against a view of the container whose transport factories are the registered ones, each wrapped. The wrapping is done when the session factory is created, so the protocol can be selected before or after the
/// verb. A registration that was replaced by an earlier decorator is a factory registration too, so decorators stack: the one that was added first is wrapped around the ones that were added after it, which is the outermost layer.
/// </para>
/// <para>
/// <b>The clock.</b> The delays of the faults run on the manual clock, so the clock that the factory is given with the request (the <see cref="TimeProvider"/> of the container) must be a <see cref="ManualTimeProvider"/>; any other clock is refused at the first connection, with a fixed message.
/// </para>
/// </remarks>
/// <param name="inner">The factory whose transports are disturbed.</param>
/// <param name="faults">The faults to put into every connection.</param>
internal sealed class FaultInjectingTransportFactory(IDeviceTransportFactory inner, FaultPlan faults) : IDeviceTransportFactory
{
	/// <summary>The message of the refusal of a connection whose clock is not a manual clock.</summary>
	internal const string NO_MANUAL_CLOCK = "The fault injection needs a ManualTimeProvider as the TimeProvider of the container: the delays of the faults run on the manual clock and never sleep.";

	/// <summary>The text of the problem that is recorded when the session factory of the domain cannot be wrapped.</summary>
	internal const string CANNOT_APPLY = "The fault injection cannot be put in front of the transport: the session factory of the credential domain is not registered by a factory delegate, which is the only registration that can be given wrapped transport factories.";

	/// <inheritdoc/>
	public string Name => inner.Name;

	/// <summary>Puts the fault injection in front of the transport factories of the builder's domain; see <see cref="TransportFactoryWrapping.Apply"/>.</summary>
	/// <param name="builder">The builder of the decorators of a credential domain.</param>
	/// <param name="faults">The faults to inject.</param>
	internal static void Apply(IDecoratorsBuilder builder, FaultPlan faults) =>
		TransportFactoryWrapping.Apply(builder, TransportDecoratorBuilderExtensions.FAULT_INJECTION_KEY, "The fault injection", CANNOT_APPLY, _ => factory => new FaultInjectingTransportFactory(factory, faults));

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The clock of the request is not a <see cref="ManualTimeProvider"/>; nothing was opened and the message is fixed (<see cref="NO_MANUAL_CLOCK"/>).</exception>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.TimeProvider is not ManualTimeProvider clock)
		{
			throw new DeviceUnsupportedException(NO_MANUAL_CLOCK);
		}

		IDeviceTransport transport = await inner.CreateAsync(request, cancellationToken).ConfigureAwait(false);
		return new FaultInjectingTransport(transport, faults, clock);
	}
}
