// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Why a recording could not be written or read.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshRecordingFault
{
	/// <summary>The storage failed.</summary>
	Storage = 0,

	/// <summary>The file is not a recording.</summary>
	NotARecording = 1,

	/// <summary>The format version is one this library does not read.</summary>
	UnknownVersion = 2,

	/// <summary>A hash does not fit the bytes before it: a frame or a part was changed, removed or moved.</summary>
	BrokenChain = 3,

	/// <summary>A length is impossible, such as one larger than a frame can be, or a header does not fit in a part.</summary>
	BadLength = 4,

	/// <summary>The recording stops before its end frame.</summary>
	Truncated = 5,

	/// <summary>The audit pipeline does not take the start of the recording.</summary>
	NotAudited = 6,
}
