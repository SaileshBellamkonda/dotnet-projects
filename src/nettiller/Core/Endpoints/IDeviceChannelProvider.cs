// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>Opens byte channels on a connection to a device, whatever the protocol of the connection is.</summary>
/// <remarks>
/// <para>
/// A package obtains the provider of a connection from the lease, so that it uses a connection that another package authenticated without referencing that
/// package.
/// </para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public interface IDeviceChannelProvider
{
	/// <summary>Gets what the connection can open.</summary>
	/// <value>The capabilities, which do not change during the life of the connection.</value>
	DeviceChannelCapabilities Capabilities { get; }

	/// <summary>Opens one channel.</summary>
	/// <param name="request">What to open.</param>
	/// <param name="cancellationToken">Cancels the opening.</param>
	/// <returns>The open channel, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <see cref="DeviceChannelRequest.Validate"/> reports a problem.</exception>
	/// <exception cref="Exceptions.DeviceUnsupportedException">Thrown when the connection cannot open a channel of this kind. Nothing is sent.</exception>
	/// <exception cref="Exceptions.DeviceBusyException">Thrown when the connection already holds its number of channels. Nothing is sent.</exception>
	/// <exception cref="Exceptions.DeviceConnectionException">Thrown when the connection is lost or closed.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	ValueTask<IDeviceChannel> OpenAsync(DeviceChannelRequest request, CancellationToken cancellationToken = default);
}
