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
/// directory nor a storage is set, when the part size is below 64 KiB or the retention is zero or negative, or when the
/// storage cannot be written.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingOptions
{
	// Room for a header with a long command line, and for frames after it.
	private const long SMALLEST_PART = 64 * 1024;

	/// <summary>Gets or sets a value that indicates whether sessions are recorded.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets a value that indicates whether what the client sends is recorded too.</summary>
	/// <value>
	/// <see langword="false"/> by default. Input can hold passwords and other secrets, which the server cannot tell from
	/// other input, so whoever turns this on keeps the recordings like secrets. Input typed while the program says that
	/// the terminal does not echo is left out, unless <see cref="RecordUnechoedInput"/> is set.
	/// </value>
	public bool RecordInput { get; set; }

	/// <summary>Gets or sets a value that indicates whether input typed without echo is recorded as well.</summary>
	/// <value>
	/// <see langword="false"/> by default, since what is typed without echo is mostly a password. It counts only with
	/// <see cref="RecordInput"/>.
	/// </value>
	public bool RecordUnechoedInput { get; set; }

	/// <summary>Gets or sets the directory the recordings are written to.</summary>
	/// <value><see langword="null"/> by default. Not used when <see cref="Storage"/> is set.</value>
	public string? Directory { get; set; }

	/// <summary>Gets or sets where the recordings are written, in place of <see cref="Directory"/>.</summary>
	/// <value><see langword="null"/> by default.</value>
	public ISshRecordingStorage? Storage { get; set; }

	/// <summary>Gets or sets the most bytes of one part, after which a new part starts.</summary>
	/// <value>100 MiB by default, at least 64 KiB. Output or input that does not fit is split over parts.</value>
	// Gap OPS-G12.
	public long MaximumPartBytes { get; set; } = 100 * 1024 * 1024;

	/// <summary>Gets or sets how long recordings are kept by <see cref="SshSessionRecorder.ApplyRetentionAsync"/>.</summary>
	/// <value><see langword="null"/>, the default, to keep every recording.</value>
	public TimeSpan? Retention { get; set; }

	/// <summary>
	/// Gets or sets a value that indicates whether a session goes on unrecorded when the storage fails, with an audit
	/// event of type <c>recording</c>.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default: a session whose recording fails ends and new sessions are refused. With
	/// <see langword="true"/>, whoever can fill the storage can stop the recording.
	/// </value>
	public bool ContinueUnrecorded { get; set; }

	/// <summary>Says why these settings, turned on, cannot work.</summary>
	internal List<string> Problems()
	{
		List<string> problems = [];

		if (Storage is null && string.IsNullOrWhiteSpace(Directory))
		{
			problems.Add("Session recording is turned on without a directory or a storage.");
		}

		if (MaximumPartBytes < SMALLEST_PART)
		{
			problems.Add($"The largest part of a recording has to be at least {SMALLEST_PART} bytes.");
		}

		if (Retention is { } retention && retention <= TimeSpan.Zero)
		{
			problems.Add("The retention of recordings has to be longer than zero.");
		}

		return problems;
	}

	/// <summary>Returns these settings as they are now.</summary>
	internal SshRecordingOptions Copy() => (SshRecordingOptions)MemberwiseClone();
}
