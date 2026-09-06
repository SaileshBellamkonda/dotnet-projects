// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device prompt could not be determined.
/// </summary>
/// <remarks>
/// <para>
/// Raised while a session is being prepared, when the prompt cannot be determined: the device printed nothing that reads as a prompt, or, on the drivers that require it,
/// the last line does not end with the character that the prompt of the platform ends with (for example <c>#</c> or <c>&gt;</c>). The message reports only how long the
/// text was; the text is device output and is never included.
/// </para>
/// <para>
/// A connectivity probe reports this failure as a failed probe (<see cref="DeviceProbeResult"/>) instead of throwing it.
/// </para>
/// </remarks>
public class DevicePromptNotFoundException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DevicePromptNotFoundException"/> class.</summary>
	public DevicePromptNotFoundException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DevicePromptNotFoundException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DevicePromptNotFoundException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DevicePromptNotFoundException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DevicePromptNotFoundException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
