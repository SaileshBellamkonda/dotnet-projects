// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The expected pattern or quiet period was not observed before the read timeout elapsed.
/// </summary>
/// <remarks>
/// <para>
/// Raised when the expected pattern (a prompt-based read) or the quiet period (a timing read) is not observed before the read timeout elapses:
/// <see cref="CommandOptions.ReadTimeout"/> for a command, <see cref="ConfigOptions.ReadTimeout"/> for configuration, and <see cref="NetTillerOptions.ReadTimeout"/> as
/// the default. A timeout of zero waits without a limit and never raises it. A commit that outlives <see cref="ConfigOptions.CommitTimeout"/> is not reported with this
/// type; see <see cref="DeviceCommitOutcomeUnknownException"/>.
/// </para>
/// <para>
/// <see cref="PartialOutput"/> holds the tail of what arrived and is device output, so it is as sensitive as any other
/// output (on a session whose output is redacted, <see cref="NetTillerOptions.RedactCommandOutput"/>, it is redacted and
/// a last line that had not ended is masked). The exchange that timed out leaves the
/// state of the shell unknown, so the session skips its cleanup when it is disposed. The workflow steps report the failure with the timeout code, which is retriable.
/// </para>
/// </remarks>
public class DeviceReadTimeoutException : DeviceReadException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceReadTimeoutException"/> class.</summary>
	public DeviceReadTimeoutException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceReadTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceReadTimeoutException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceReadTimeoutException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceReadTimeoutException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets the output received before the timeout, truncated by the engine.</summary>
	/// <value>Partial output, or <see langword="null"/>.</value>
	public string? PartialOutput { get; init; }
}
