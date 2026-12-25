// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers;

/// <summary>
/// Adds a layer on top of a carrier that was accepted, such as TLS or the reading of a relay header.
/// </summary>
/// <remarks>
/// <para>
/// This is the accepting side of composition. Several layers are applied from the outermost inwards, each to the result
/// of the one before, and SSH runs on the last result.
/// </para>
/// <para>
/// A layer that reads a relay header, such as that of the PROXY protocol, takes it only from the relays its own settings
/// name and fails the connection of any other source. The addresses of its carrier are then those of the header.
/// </para>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshCarrierLayer
{
	/// <summary>
	/// Gets whether the layer gives its result another remote address than that of the carrier under it, such as the
	/// client a relay header names.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default. A server then holds its limit of unauthenticated connections per source against
	/// the peer that connected, from the start, and judges its address before any layer. Where one of its layers says
	/// <see langword="true"/>, the client is known once the last such layer is up: the address lists, the limit and the
	/// address policies apply there, before the layers that follow. A layer that replaces the address has to say so, or
	/// all clients behind one relay share the limit of the relay.
	/// </value>
	bool ReplacesRemoteEndPoint => false;

	/// <summary>Sets the layer up on an accepted carrier.</summary>
	/// <param name="inner">
	/// The carrier under the layer. The call takes it over: the result disposes it, and a failed or cancelled call
	/// disposes it before it ends.
	/// </param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Time limits on the layer
	/// arrive through it.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the carrier on top. It completes once the layer has what it needs,
	/// and bytes read beyond that are the first the result delivers. Its addresses are those of
	/// <paramref name="inner"/> unless the layer learned others.
	/// </returns>
	/// <exception cref="SshCarrierException">
	/// Thrown when this layer or one under it fails. A failure from under it is passed on as it is, so that it names the
	/// layer that failed.
	/// </exception>
	ValueTask<ISshCarrier> AcceptAsync(ISshCarrier inner, CancellationToken cancellationToken = default);
}
