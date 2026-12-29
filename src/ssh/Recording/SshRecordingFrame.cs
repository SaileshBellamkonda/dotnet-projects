// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// One verified frame read from a recording.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingFrame
{
	/// <summary>Gets what the frame holds.</summary>
	/// <value>The kind. The end frame is not returned by the reader.</value>
	public required SshRecordingFrameKind Kind { get; init; }

	/// <summary>Gets when the frame was written.</summary>
	/// <value>The time since the start of the recording.</value>
	public required TimeSpan Offset { get; init; }

	/// <summary>Gets the bytes of output or input.</summary>
	/// <value>Empty for other kinds.</value>
	public ReadOnlyMemory<byte> Data { get; init; }

	/// <summary>Gets the new width of a resize.</summary>
	/// <value>In characters; 0 for other kinds.</value>
	public uint Columns { get; init; }

	/// <summary>Gets the new height of a resize.</summary>
	/// <value>In characters; 0 for other kinds.</value>
	public uint Rows { get; init; }

	/// <summary>Gets the exit status.</summary>
	/// <value>0 for other kinds.</value>
	public uint ExitStatus { get; init; }

	/// <summary>Gets the signal that ended the session.</summary>
	/// <value>Without <c>SIG</c>; <see langword="null"/> for other kinds. Untrusted.</value>
	public string? SignalName { get; init; }
}
