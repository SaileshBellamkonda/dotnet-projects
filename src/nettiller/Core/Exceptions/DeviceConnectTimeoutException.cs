// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Connecting to a device timed out.
/// </summary>
/// <remarks>
/// <para>
/// Raised when a connection attempt does not complete within the connection timeout (<see cref="NetTillerOptions.ConnectionTimeout"/>, 30 seconds by default), and when
/// the SSH layer reports a timeout while connecting. The message names only the endpoint.
/// </para>
/// <para>
/// A timeout while connecting says nothing about the device, so it is transient and retriable; the workflow steps report it with the timeout code. It is distinct from
/// <see cref="DeviceReadTimeoutException"/>, which reports a silent device on an established session.
/// </para>
/// </remarks>
public class DeviceConnectTimeoutException : DeviceConnectionException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceConnectTimeoutException"/> class.</summary>
	public DeviceConnectTimeoutException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConnectTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceConnectTimeoutException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConnectTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceConnectTimeoutException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
