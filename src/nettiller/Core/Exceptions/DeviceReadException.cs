// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Reading from the device channel failed.
/// </summary>
/// <remarks>
/// <para>
/// The base type of the failures that occur while reading from an established session. The session raises it directly when the channel was closed by the remote device,
/// when the evaluation of a regular expression on the device output or on a command exceeds its match timeout (the <see cref="RegexMatchTimeoutException"/> is then the inner exception; a session operation never raises it on its own), and when the caller asked for a parsing failure to be raised
/// (<see cref="CommandOptions.ThrowOnParseError"/>). <see cref="DeviceReadTimeoutException"/> (a silent device) and <see cref="DeviceOutputLimitExceededException"/> (too
/// much output) are the derived types.
/// </para>
/// <para>
/// The messages that the engine raises never quote the pattern or the output. A read pattern is normally derived from what was sent (the device prompt, a command), so
/// quoting it would disclose a host name or command text.
/// </para>
/// </remarks>
public class DeviceReadException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceReadException"/> class.</summary>
	public DeviceReadException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceReadException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceReadException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceReadException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceReadException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
