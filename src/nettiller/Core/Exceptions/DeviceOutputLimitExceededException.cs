// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device sent more output than the session may buffer (<see cref="NetTillerOptions.MaxBufferedOutputLength"/>), so the read was stopped.
/// </summary>
/// <remarks>
/// <para>
/// Raised wherever the limit is enforced: by the read loops of a session (a pattern read, a quiet-period read, a command, a pause, a
/// discard of the buffer), by the concatenation of the output of the lines of a configuration send (and of its commit; the replies to leaving
/// configuration mode and to a save are not added to that total), by the expansion of an escape sequence that would
/// grow the text past the limit, and by the SSH transport when text piled up unread beyond the limit. It derives from
/// <see cref="DeviceReadException"/>, so a handler of read failures keeps working, but it is deterministic: the same command prints the same amount
/// again, so a caller that retries on read failures should not retry this one. Raise
/// <see cref="NetTillerOptions.MaxBufferedOutputLength"/> (or <see cref="CommandOptions.MaxBufferedOutputLength"/> for one command) when the device
/// legitimately prints that much, or narrow the command.
/// </para>
/// <para>
/// The message names the limit and never contains any of the device output (it can hold secrets). The device may still be sending when this is
/// raised, so the state of the shell is unknown afterwards and the session is closed without the graceful logout, as after any failed operation.
/// The failure of the transport additionally means that output was discarded, so that session cannot be used any more.
/// </para>
/// </remarks>
public class DeviceOutputLimitExceededException : DeviceReadException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceOutputLimitExceededException"/> class.</summary>
	public DeviceOutputLimitExceededException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceOutputLimitExceededException"/> class.</summary>
	/// <param name="message">The error message; it must not contain device output.</param>
	public DeviceOutputLimitExceededException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceOutputLimitExceededException"/> class.</summary>
	/// <param name="message">The error message; it must not contain device output.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceOutputLimitExceededException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the limit that was exceeded.</summary>
	/// <value>The most characters that could be buffered (the effective <see cref="NetTillerOptions.MaxBufferedOutputLength"/> or <see cref="CommandOptions.MaxBufferedOutputLength"/>); zero when it is not known.</value>
	public int Limit { get; init; }
}
