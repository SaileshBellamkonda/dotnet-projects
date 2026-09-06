// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The device type or requested operation is not supported.
/// </summary>
/// <remarks>
/// <para>
/// Raised when the device type or the requested operation cannot be honored: a device type that is not registered or has no built-in display command for a configuration
/// source, a platform without a commit or a save command, a file transfer for a platform that has no transfer support, or an option that the platform cannot satisfy (for
/// example discarding the candidate configuration). Messages name the device type and never quote device output.
/// </para>
/// <para>
/// The refusals are deterministic for a given device type and request, so repeating the same request repeats them, with two exceptions that depend on what the device
/// reports: a candidate configuration that already holds uncommitted changes makes a send with <see cref="ConfigOptions.DiscardCandidateOnError"/> refuse (the changes
/// can be gone later), and FortiOS can report a version that the driver does not know. The workflow steps report the type as non-retriable. A device that answered with
/// an error is a <see cref="DeviceConfigException"/>, not this type.
/// </para>
/// </remarks>
public class DeviceUnsupportedException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceUnsupportedException"/> class.</summary>
	public DeviceUnsupportedException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceUnsupportedException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceUnsupportedException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceUnsupportedException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceUnsupportedException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
