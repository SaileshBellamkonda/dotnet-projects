// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The connection to a device could not be established or was lost.
/// </summary>
/// <remarks>
/// <para>
/// Raised for a failure to open or keep a connection that has no more specific category: by <see cref="IDeviceSessionFactory"/> when it opens the SSH connection (for
/// example an unreachable host, a refused socket, or an SSH disconnect), by the SCP client when it cannot open its own connection, and by the SSH transport when the
/// device closed the channel before a write. The message names only the endpoint (or the jump host) and a short cause. The derived types cover the specific causes:
/// <see cref="DeviceAuthenticationException"/>, <see cref="DeviceHostKeyException"/>, and <see cref="DeviceConnectTimeoutException"/>.
/// </para>
/// <para>
/// The general case is transient and the workflow steps classify it as retriable; authentication and host-key failures are deterministic and are not. The SSH exception
/// that caused the failure is kept as the inner exception only as a sanitized stand-in that carries no text the device sent, so the inner exception does not carry device
/// text into logs.
/// </para>
/// </remarks>
public class DeviceConnectionException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceConnectionException"/> class.</summary>
	public DeviceConnectionException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConnectionException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceConnectionException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceConnectionException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceConnectionException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
