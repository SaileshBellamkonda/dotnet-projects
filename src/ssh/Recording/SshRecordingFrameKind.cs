// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// What a frame of a recording holds.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshRecordingFrameKind
{
	/// <summary>No kind; no frame is written with it.</summary>
	None = 0,

	/// <summary>Bytes sent to the client, extended data included.</summary>
	Output = 1,

	/// <summary>Bytes the client sent.</summary>
	Input = 2,

	/// <summary>A change of the terminal size.</summary>
	Resize = 3,

	/// <summary>The exit status of the session.</summary>
	ExitStatus = 4,

	/// <summary>The signal that ended the session.</summary>
	ExitSignal = 5,

	/// <summary>The mark that closes a complete recording.</summary>
	End = 6,
}
