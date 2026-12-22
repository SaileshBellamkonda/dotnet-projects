// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// The settings of session recording.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. A server does not start with recording turned on when neither a
/// directory nor a storage is set, when a size or time is zero or negative, or when the storage cannot be written.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingOptions
{
	/// <summary>Gets or sets a value that indicates whether sessions are recorded.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets a value that indicates whether what the client sends is recorded too.</summary>
	/// <value>
	/// <see langword="false"/> by default. Input can hold passwords and other secrets, which the server cannot tell from
	/// other input, so whoever turns this on keeps the recordings like secrets.
	/// </value>
	public bool RecordInput { get; set; }

	/// <summary>Gets or sets the directory the recordings are written to.</summary>
	/// <value><see langword="null"/> by default. Not used when <see cref="Storage"/> is set.</value>
	public string? Directory { get; set; }

	/// <summary>Gets or sets where the recordings are written, in place of <see cref="Directory"/>.</summary>
	/// <value><see langword="null"/> by default.</value>
	public ISshRecordingStorage? Storage { get; set; }

	/// <summary>Gets or sets the most bytes of one part, after which a new part starts.</summary>
	/// <value>100 MiB by default. A frame that does not fit is split over parts.</value>
	public long MaximumPartBytes { get; set; } = 100 * 1024 * 1024;

	/// <summary>Gets or sets how long recordings are kept by <see cref="SshSessionRecorder.ApplyRetentionAsync"/>.</summary>
	/// <value><see langword="null"/>, the default, to keep every recording.</value>
	public TimeSpan? Retention { get; set; }

	/// <summary>
	/// Gets or sets a value that indicates whether a session goes on unrecorded when the storage fails, with an audit
	/// event of type <c>recording</c>.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default: a session whose recording fails ends and new sessions are refused.
	/// </value>
	public bool ContinueUnrecorded { get; set; }
}
