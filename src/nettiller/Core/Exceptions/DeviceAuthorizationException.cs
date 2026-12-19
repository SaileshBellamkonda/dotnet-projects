// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device refused a request of an identity that it had authenticated.
/// </summary>
/// <remarks>
/// <para>
/// The identity is known to the device and the request is not permitted for it. The failure is not retriable and leaves the device untouched. It is not a <see cref="DeviceAuthenticationException"/>:
/// authentication failures count toward the lockout limit of the connection guard, and a denied request must never lock an account.
/// </para>
/// </remarks>
public class DeviceAuthorizationException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceAuthorizationException"/> class.</summary>
	public DeviceAuthorizationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceAuthorizationException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceAuthorizationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceAuthorizationException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceAuthorizationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
