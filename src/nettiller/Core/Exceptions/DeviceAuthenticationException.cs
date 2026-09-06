// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device rejected the supplied credentials.
/// </summary>
/// <remarks>
/// <para>
/// Raised while a connection is opened, when the SSH server refuses the credentials; for a connection through a jump host the same type reports a refusal by the bastion.
/// The message names only the endpoint and never contains a credential.
/// </para>
/// <para>
/// The failure is deterministic: repeating the connection with the same credentials repeats the refusal and can lock the account, so it should not be retried. The workflow
/// steps report it as non-retriable. The type derives from <see cref="DeviceConnectionException"/>, so a handler for the base type also catches it; test for it
/// first when the two are handled differently.
/// </para>
/// <para>
/// Not every failure of this type means that the device said no. The type also reports a secret that could not be resolved, a user name or credential that is not configured, a login that
/// did not finish in time, a device that closed the connection during the login, and a password that has expired. <see cref="IsDeviceRefusal"/> tells the first group apart: it is
/// <see langword="true"/> only where an attempt reached the device and the device refused the credentials it was given. A caller that counts failed attempts to protect an account from being
/// locked counts only those.
/// </para>
/// <para>
/// A connection guard that refuses an attempt because earlier refusals reached the lockout limit raises this type with <see cref="NetTillerException.FailureKind"/> set to
/// <see cref="NetTillerFailureKind.LockoutGuard"/>. The device was not contacted, so <see cref="IsDeviceRefusal"/> is <see langword="false"/> on that exception and a refused attempt never
/// counts toward the limit again.
/// </para>
/// </remarks>
public class DeviceAuthenticationException : DeviceConnectionException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceAuthenticationException"/> class.</summary>
	public DeviceAuthenticationException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceAuthenticationException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceAuthenticationException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceAuthenticationException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceAuthenticationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets whether the device itself refused the credentials it was given.</summary>
	/// <value>
	/// <see langword="true"/> when an attempt reached the device and the device rejected the credentials (the SSH server refused them, a login dialog was refused or asked for the credentials again, a
	/// firewall's login dialogue was not accepted); <see langword="false"/> by default, and for every failure of this type that is not such a refusal: a secret that could not be resolved, a user
	/// name or authentication method that is not configured, a login that did not finish in time, a device that closed the connection during the login, an expired password, and a connection
	/// guard's lockout refusal.
	/// </value>
	/// <remarks>
	/// The default is <see langword="false"/> so that a throw site counts as a refusal only when it is known to be one: code that counts refusals toward a lockout limit never counts a failure that
	/// the local configuration or secret store caused. A stack that reports every authentication failure of the SSH library through one mapping (including a server asking for more than the
	/// password) marks all of them, because each one is an attempt that reached the device.
	/// </remarks>
	public bool IsDeviceRefusal { get; init; }
}
