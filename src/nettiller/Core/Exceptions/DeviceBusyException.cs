// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// No session slot for the device became available in time.
/// </summary>
/// <remarks>
/// <para>
/// Raised when the per-device gate could not grant a session slot within <see cref="NetTillerOptions.SessionAcquireTimeout"/>. The gate limits the sessions this process
/// opens to one device to <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> (one by default), because a device has few management sessions. The limit is local
/// to the process.
/// </para>
/// <para>
/// The exception describes a wait for a slot, not a fault of the device, and it is retriable; the workflow steps report it with a dedicated code.
/// </para>
/// </remarks>
public class DeviceBusyException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceBusyException"/> class.</summary>
	public DeviceBusyException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceBusyException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceBusyException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceBusyException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceBusyException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
