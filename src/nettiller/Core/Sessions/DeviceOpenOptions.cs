// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Options for opening a session that the caller holds.
/// </summary>
/// <remarks>
/// <para>
/// Passed to <see cref="INetTillerDeviceClient.OpenAsync"/>; <see langword="null"/> means the defaults. It carries only what a one-shot call has no need for: whether the session enters the privileged mode, and how long the
/// lease lasts without a renewal. The timeouts, the credentials and the device key come from the credential domain and the <see cref="DeviceTarget"/>, as they do for every other call.
/// </para>
/// <para>
/// The record is immutable; derive a variation with a <see langword="with"/> expression. The setter of <see cref="LeaseTtl"/> validates eagerly.
/// </para>
/// </remarks>
public sealed record DeviceOpenOptions
{
	/// <summary>Gets whether the session enters the privileged (enable) mode after it is opened.</summary>
	/// <value><see langword="true"/> by default: when a secret is configured and the platform has a privileged mode, the
	/// session is in it when <see cref="INetTillerDeviceClient.OpenAsync"/> returns, as for
	/// <see cref="INetTillerClient.ExecuteAsync{T}"/>. <see langword="false"/> leaves the session in the mode the login
	/// ended in.</value>
	public bool Enable { get; init; } = true;

	/// <summary>Gets how long the lease lasts without a renewal.</summary>
	/// <value>A positive duration, or <see langword="null"/> for <see cref="DeviceLeaseRequest.DefaultTtl"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is zero or negative.</exception>
	/// <remarks>Only a coordinator that shares leases between processes uses it (see <see cref="DeviceLeaseRequest.Ttl"/>); a lease of the in-process coordinator lasts until it is disposed.</remarks>
	public TimeSpan? LeaseTtl
	{
		get;
		init
		{
			if (value is { } ttl)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(ttl, TimeSpan.Zero, nameof(LeaseTtl));
			}

			field = value;
		}
	}
}
