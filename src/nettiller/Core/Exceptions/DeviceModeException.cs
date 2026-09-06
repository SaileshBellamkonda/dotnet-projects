// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The session failed to enter or exit a device mode (enable or configuration).
/// </summary>
/// <remarks>
/// <para>
/// A mode failure is deterministic and not worth retrying: the device answered, but the mode was not reached (for example a
/// wrong enable secret, which a retry would only repeat and could lock the account). <see cref="Kind"/> says which mode failed, so a
/// caller can tell an enable (secret) problem from a configuration mode problem. Messages never contain device output or secrets.
/// </para>
/// </remarks>
public class DeviceModeException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceModeException"/> class.</summary>
	public DeviceModeException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceModeException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceModeException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceModeException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceModeException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets which mode could not be entered or left.</summary>
	/// <value>A <see cref="DeviceModeKind"/>; <see cref="DeviceModeKind.Unknown"/> unless the thrower said otherwise.</value>
	public DeviceModeKind Kind { get; init; }
}
