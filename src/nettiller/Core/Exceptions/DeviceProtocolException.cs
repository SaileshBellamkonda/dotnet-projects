// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device sent something that breaks the rules of the protocol.
/// </summary>
/// <remarks>
/// <para>
/// Raised for a malformed hello or frame, a reply that violates the schema, an unexpected message, or a message that cannot be decoded. The failure is not retriable, and the state of the device
/// is unknown, because the request may have been carried out before the reply went wrong.
/// </para>
/// </remarks>
public class DeviceProtocolException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceProtocolException"/> class.</summary>
	public DeviceProtocolException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceProtocolException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceProtocolException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceProtocolException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceProtocolException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
