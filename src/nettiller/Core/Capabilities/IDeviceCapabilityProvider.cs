// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Offers one facility of a connection (a channel provider, a file transfer, a session of another protocol, a state source) to a lease.
/// </summary>
/// <typeparam name="T">The facility the provider offers: an interface or a sealed type of the plugin. It is the key by which a consumer asks for it.</typeparam>
/// <remarks>
/// <para>
/// A plugin registers providers in the service collection, one closed generic per facility (<c>IDeviceCapabilityProvider&lt;IFileTransferProvider&gt;</c>), with
/// <see cref="NetTillerCapabilityBuilderExtensions.AddCapabilityProvider{TCapability, TProvider}"/>; the providers are shared by every credential domain, so a provider tells alternatives apart by the transport of the lease it is asked
/// about. A lease resolves a facility on first use: it takes the registered providers in registration order, asks each with a
/// <see cref="DeviceCapabilityContext"/>, and keeps the first that returns a value for the life of the lease. Nothing in this contract names a <see cref="Type"/> at run time: the facility is a
/// generic argument, so resolution is a plain closed-generic service lookup that survives trimming and native AOT.
/// </para>
/// <para>
/// A provider returns <see langword="null"/> when it does not apply to the lease (the platform lacks the protocol that it needs, the transport is Telnet), not an exception. It may build on other facilities of
/// the same lease through <see cref="DeviceCapabilityContext.GetCapabilityAsync{TCapability}"/>: a provider of another protocol asks for the channel provider of the connection instead of opening its own connection.
/// </para>
/// <para>
/// The lease owns what a provider returns. A facility that implements <see cref="IAsyncDisposable"/> (or <see cref="IDisposable"/>) is disposed when the lease ends, after the connection has been closed, newest first and each within the close bound of the connection. A provider is a
/// stateless factory shared by all leases, so it must be safe for concurrent calls and keep nothing about a lease except through the facility it returns.
/// </para>
/// </remarks>
public interface IDeviceCapabilityProvider<T>
	where T : class
{
	/// <summary>Creates the facility for a lease, or declines.</summary>
	/// <param name="context">What the provider may know about the lease.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the facility, or <see langword="null"/> when this provider does not apply to the lease.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<T?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default);
}
