// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// What a device lease asks of a session when the lease is lost.
/// </content>
public sealed partial class DeviceSession
{
	/// <summary>Cuts the connection at once because the right to use the device is gone.</summary>
	/// <remarks>
	/// The session is marked as one whose shell cannot be vouched for, so closing it skips the graceful logout and the cleanup that would write to a device another holder may own now, and the transport is
	/// aborted, once, so that a call blocked inside the wire library is freed and every further operation fails with a connection error. It never throws and can be repeated. A transport that cannot be aborted
	/// keeps its connection until the session is closed; the lease then refuses to hand the session out.
	/// </remarks>
	internal void Abandon()
	{
		_ = _state.Poison();
		AbortTransport();
	}
}
