// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>A datagram is not an SNMP message this package accepts. The message is a fixed text and never holds the bytes.</summary>
public sealed class SnmpDecodeException : DeviceProtocolException
{
	/// <summary>Initializes a new instance of the <see cref="SnmpDecodeException"/> class.</summary>
	public SnmpDecodeException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SnmpDecodeException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SnmpDecodeException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SnmpDecodeException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SnmpDecodeException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SnmpDecodeException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="offset">The position in the datagram at which decoding stopped.</param>
	public SnmpDecodeException(string message, int offset)
		: base(message) => Offset = offset;

	/// <summary>Gets the position in the datagram at which decoding stopped.</summary>
	/// <value>0 when it is not known.</value>
	public int Offset { get; }
}
