// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The exception that a replay throws when the session wrote something that the recording does not expect at that point.
/// </summary>
/// <remarks>
/// <para>
/// The message is a diff of what was expected and what was written. It holds no secret: both texts are masked with the secrets of the connection and with the rules that mask the secrets of a device configuration before they are written into it, control characters are written as
/// escapes, long lines are cut, and the host and the session of the recording are not named. The masking has the limits of <see cref="SecretMasker"/>: a secret of fewer than three characters, a short secret inside a longer word and a secret that is not among the secrets of the connection
/// are not recognised.
/// </para>
/// <para>
/// A mismatch is final. The failure is not retriable and it changed nothing on a device, because there is none.
/// </para>
/// </remarks>
public sealed class ReplayMismatchException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="ReplayMismatchException"/> class.</summary>
	public ReplayMismatchException()
	{
		IsRetriable = false;
		DeviceStateImpact = DeviceStateImpact.None;
	}

	/// <summary>Initializes a new instance of the <see cref="ReplayMismatchException"/> class.</summary>
	/// <param name="message">The diff of what was expected and what was written.</param>
	public ReplayMismatchException(string message)
		: base(message)
	{
		IsRetriable = false;
		DeviceStateImpact = DeviceStateImpact.None;
	}

	/// <summary>Initializes a new instance of the <see cref="ReplayMismatchException"/> class.</summary>
	/// <param name="message">The diff of what was expected and what was written.</param>
	/// <param name="innerException">The underlying exception.</param>
	public ReplayMismatchException(string message, Exception innerException)
		: base(message, innerException)
	{
		IsRetriable = false;
		DeviceStateImpact = DeviceStateImpact.None;
	}

	/// <summary>Gets the mode of the replay that found the difference.</summary>
	/// <value>The mode that the replay was started with; <see cref="ReplayMode.Strict"/> when the exception was made without one.</value>
	public ReplayMode Mode { get; init; }
}
