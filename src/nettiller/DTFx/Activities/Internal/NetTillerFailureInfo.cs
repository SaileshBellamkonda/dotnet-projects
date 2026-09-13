// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Describes a classified failure: its <see cref="DeviceErrorCodes"/> value, the failure data of the library, and a message that is already scrubbed and bounded.
/// </summary>
/// <param name="Code">The error code.</param>
/// <param name="Message">The scrubbed, bounded message.</param>
/// <param name="Kind">The category of the failure, read from the data of the library's exception; <see langword="null"/> when the failure did not come from the library.</param>
/// <param name="IsRetriable">Whether repeating the operation can succeed: the library's classification when the failure came from it, otherwise the retry class of <paramref name="Code"/>.</param>
/// <param name="Impact">What the failure did to the device, as far as it is known: the library's data for its own exceptions, <see cref="DeviceStateImpact.None"/> for a request that was refused before anything was sent, and <see cref="DeviceStateImpact.Unknown"/> for every other failure.</param>
internal sealed record NetTillerFailureInfo(string Code, string Message, DeviceFailureKind? Kind, bool IsRetriable, DeviceStateImpact Impact)
{
	/// <summary>
	/// Initializes a failure that carries only a code, such as the timeout the activity enforces itself.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <param name="message">The scrubbed, bounded message.</param>
	public NetTillerFailureInfo(string code, string message)
		: this(code, message, null, !NetTillerFailure.IsNonRetriableCode(code), DeviceStateImpact.Unknown)
	{
	}
}
