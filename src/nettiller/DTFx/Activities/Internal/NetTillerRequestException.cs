// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Signals that a request cannot be served as written, found while the activity runs but before any session is opened.
/// </summary>
/// <remarks>
/// <see cref="NetTillerFailureMapper"/> maps it to <see cref="DeviceErrorCodes.UNSUPPORTED"/> (non-retriable), and the executor reports it as one
/// Warning line like every other classified failure, so a request problem is not logged as an unclassified defect and is not retried. The message
/// is safe to surface: it names what is wrong and never quotes request text.
/// </remarks>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "The exception never leaves the activity layer: the executor turns it into a DurableTaskFailureException.")]
internal sealed class NetTillerRequestException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerRequestException"/> class.
	/// </summary>
	public NetTillerRequestException()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerRequestException"/> class.
	/// </summary>
	/// <param name="message">The message. It must not quote request text.</param>
	public NetTillerRequestException(string message)
		: base(message)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="NetTillerRequestException"/> class.
	/// </summary>
	/// <param name="message">The message. It must not quote request text.</param>
	/// <param name="innerException">The underlying exception.</param>
	public NetTillerRequestException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
