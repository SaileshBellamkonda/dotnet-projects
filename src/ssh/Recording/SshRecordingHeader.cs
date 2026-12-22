// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// The verified header of one part of a recording.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingHeader
{
	/// <summary>Gets the version of the format.</summary>
	/// <value><see cref="SshRecordingFormat.VERSION"/>.</value>
	public required ushort Version { get; init; }

	/// <summary>Gets the session that was recorded.</summary>
	/// <value>As the header holds it. The names in it come from the peer and are untrusted.</value>
	public required SshRecordingContext Session { get; init; }

	/// <summary>Gets when the recording started.</summary>
	/// <value>In UTC.</value>
	public required DateTimeOffset Started { get; init; }

	/// <summary>Gets the number of the part.</summary>
	/// <value>Starts at 1.</value>
	public required int Part { get; init; }
}
