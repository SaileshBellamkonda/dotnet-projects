// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// What an <see cref="IDeviceCapabilityProvider{T}"/> may know about the lease it serves.
/// </summary>
/// <remarks>
/// <para>
/// The context gives a provider the lease's identity and the transport that opened it, and lets it build on the other facilities of the same lease. <see cref="DeviceTransport"/> is the
/// transport the CLI session uses; a provider from the package that created the transport recognizes its own type and reaches the connection behind it, which is how the SSH package finds the
/// authenticated connection to open channels on. A provider must not read or write through <see cref="DeviceTransport"/> itself: it belongs to the CLI session.
/// </para>
/// <para>
/// The engine supplies the implementation; a test derives its own. Every member is public and the constructor is protected.
/// </para>
/// </remarks>
public abstract class DeviceCapabilityContext
{
	/// <summary>Initializes a new instance of the <see cref="DeviceCapabilityContext"/> class.</summary>
	protected DeviceCapabilityContext()
	{
	}

	/// <summary>Gets the device type of the lease, as resolved by the driver registry.</summary>
	/// <value>A device type such as <c>cisco_ios</c>.</value>
	public abstract string DeviceType { get; }

	/// <summary>Gets the description of the session protocol that opened the lease.</summary>
	/// <value>The descriptor of the session protocol of the credential domain that opened the lease. A provider tells
	/// alternatives apart by its <see cref="TransportDescriptor.Key"/>, which the package of the protocol owns, or by what
	/// the descriptor declares, for example <see cref="TransportDescriptor.Login"/>.</value>
	public abstract TransportDescriptor Transport { get; }

	/// <summary>Gets the transport of the CLI session of the lease.</summary>
	/// <value>The transport that was opened for the lease; the type is the one the transport package created.</value>
	public abstract IDeviceTransport DeviceTransport { get; }

	/// <summary>Gets the endpoint of the lease, or <see langword="null"/> for a command-line lease. It holds no secret.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public virtual ResolvedEndpoint? Endpoint => null;

	/// <summary>Gets the logger of the lease. The default logs nothing.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public virtual ILogger Logger => NullLogger.Instance;

	/// <summary>Gets the clock of the lease. The default is <see cref="TimeProvider.System"/>.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public virtual TimeProvider TimeProvider => TimeProvider.System;

	/// <summary>Asks the lease for another facility.</summary>
	/// <typeparam name="TCapability">The facility.</typeparam>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the facility, or <see langword="null"/> when no provider offers it for this lease.</returns>
	/// <remarks>
	/// <para>
	/// The lease resolves the facility once and returns the same instance afterwards. A provider that asks for a facility whose own provider asks for the first one is a cycle; the lease
	/// detects it and fails the second request with an <see cref="InvalidOperationException"/>. A provider that throws is reported to the requester as a <see cref="NetTillerException"/> with fixed text that
	/// carries the classification of the failure and none of its message; the request is not remembered, so a later request asks again. A cancelled request is not remembered either.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public abstract ValueTask<TCapability?> GetCapabilityAsync<TCapability>(CancellationToken cancellationToken = default)
		where TCapability : class;
}
