// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Recording;

/// <summary>
/// The constants and the layout of the recording format, version 1.
/// </summary>
/// <remarks>
/// <para>
/// Integers are big-endian and strings are encoded as in RFC 4251 section 5. A recording is one or more part files that
/// are only ever appended to. Parts are named <c>&lt;recording&gt;-&lt;part&gt;.sshrec</c>, where the part number has four
/// digits and starts at 1, so that names sort in the order of the parts.
/// </para>
/// <para>
/// A part starts with a header: the six ASCII bytes <c>GBSREC</c>, <c>uint16</c> version, <c>uint32</c> length of the
/// metadata, the metadata, and SHA-256 of all header bytes before the hash. The metadata is: string recording id,
/// string connection id, string user name, string remote endpoint, string command, string terminal type, <c>uint32</c>
/// columns, <c>uint32</c> rows, <c>uint64</c> start time in microseconds since 1970-01-01 UTC, <c>uint32</c> part number
/// and string hash of the last frame of the part before, empty in part 1. An empty string stands for a value that the
/// session does not have.
/// </para>
/// <para>
/// Frames follow. A frame is <c>uint32</c> length of the body, the body, and SHA-256 of the previous hash, the length
/// and the body. The previous hash of the first frame is the header hash. A body is one byte of
/// <see cref="SshRecordingFrameKind"/>, <c>uint64</c> microseconds since the start of the recording and the payload:
/// the bytes themselves, at most 65536, for output and input; <c>uint32</c> columns and <c>uint32</c> rows for a resize;
/// <c>uint32</c> for an exit status; a string for an exit signal; <c>uint64</c> count of the frames before it, over all
/// parts, for the end frame. The last part ends with the end frame, so that frames removed from the end are noticed.
/// </para>
/// <para>
/// The chain detects a change by anyone who does not recompute it. It is not a signature; the audit event of a completed
/// recording holds the hash of its end frame, which a recomputed chain does not have.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshRecordingFormat
{
	/// <summary>The ASCII text every part starts with.</summary>
	public const string MAGIC = "GBSREC";

	/// <summary>The version of the format this library writes, and the only one it reads.</summary>
	public const ushort VERSION = 1;

	/// <summary>The length of each hash of the chain, in bytes.</summary>
	public const int HASH_LENGTH = 32;

	/// <summary>The file name extension of a part.</summary>
	public const string FILE_EXTENSION = ".sshrec";

	// The magic, the version and the length of the metadata.
	internal const int HEADER_PREFIX_LENGTH = 6 + sizeof(ushort) + sizeof(uint);

	// The kind and the time, with which every frame body starts.
	internal const int BODY_PREFIX_LENGTH = sizeof(byte) + sizeof(ulong);

	// What a frame takes besides its payload.
	internal const int FRAME_OVERHEAD = sizeof(uint) + BODY_PREFIX_LENGTH + HASH_LENGTH;

	// The most output or input of one frame; a reader allocates no more for a frame.
	internal const int MAXIMUM_PAYLOAD = 64 * 1024;

	// The most metadata of a header; a reader allocates no more for one.
	internal const int MAXIMUM_METADATA = 1024 * 1024;

	// The longest signal name that is kept, and the largest payload that is not output or input with it.
	internal const int MAXIMUM_SIGNAL_LENGTH = 256;

	internal const int MAXIMUM_FIXED_PAYLOAD = sizeof(uint) + MAXIMUM_SIGNAL_LENGTH;
}
