// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The spans and metrics of the SFTP server, under the activity source and the meter <c>GoldBull.Ssh.Sftp.Server</c>.
/// </summary>
/// <remarks>
/// <para>
/// No tag holds a user, a path, a name, data or an error message. A request type or a status code the server does not
/// know is reported as <c>other</c>, as is the type an added extension brings. The size of a transfer is on its span only.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshSftpServerTelemetry
{
	/// <summary>A file that was read: a transfer to the client.</summary>
	public const string DOWNLOAD = "download";

	/// <summary>A file that was written: a transfer from the client.</summary>
	public const string UPLOAD = "upload";

	private const string NAME = "GoldBull.Ssh.Sftp.Server";
	private const string OTHER = "other";
	private const string DIRECTION = "ssh.sftp.transfer.direction";
	private const string ERROR_TYPE = "error.type";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenSessions =
		Instruments.CreateUpDownCounter<long>("ssh.sftp.server.sessions", "{session}", "The SFTP sessions that are served.");

	private static readonly Counter<long> Requests =
		Instruments.CreateCounter<long>("ssh.sftp.server.requests", "{request}", "The requests that were answered.");

	private static readonly Histogram<double> TransferDuration = Instruments.CreateHistogram(
		"ssh.sftp.server.transfer.duration",
		unit: "s",
		description: "The time from the first read or write of an open file until it is closed.",
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.05, 0.1, 0.5, 1, 5, 10, 30, 60, 300, 600, 3600] });

	private static readonly Counter<long> TransferredBytes =
		Instruments.CreateCounter<long>("ssh.sftp.server.transfer.io", "By", "The bytes of files that were sent to clients and written for them.");

	public static void SessionStarted() => OpenSessions.Add(1);

	public static void SessionEnded() => OpenSessions.Add(-1);

	/// <summary>Counts an answered request by its type and the status of its reply.</summary>
	/// <param name="type">The packet type of the request.</param>
	/// <param name="reply">The packet that answers it.</param>
	public static void CountRequest(byte type, ReadOnlySpan<byte> reply)
	{
		string status = nameof(SshSftpStatusCode.Ok);

		if (reply.Length >= 9 && reply[0] == SshSftpPacketTypes.STATUS)
		{
			SshSftpStatusCode code = (SshSftpStatusCode)BinaryPrimitives.ReadUInt32BigEndian(reply[5..]);
			status = Enum.IsDefined(code) ? code.ToString() : OTHER;
		}

		Requests.Add(1, new TagList { { "ssh.sftp.request", Known(type) }, { "ssh.sftp.status", status } });
	}

	/// <summary>Starts a span that ends elsewhere, without making it the parent of what the session does next.</summary>
	public static Activity? StartTransfer()
	{
		Activity? previous = Activity.Current;
		Activity? span = Source.StartActivity("ssh.sftp.transfer", ActivityKind.Server);
		Activity.Current = previous;

		return span;
	}

	public static void CountBytes(string direction, long count) => TransferredBytes.Add(count, new TagList { { DIRECTION, direction } });

	/// <summary>Ends what measures the transfer of one open file.</summary>
	/// <param name="span">The span of the transfer.</param>
	/// <param name="direction"><see cref="UPLOAD"/>, <see cref="DOWNLOAD"/> or <c>both</c>.</param>
	/// <param name="bytes">The bytes that were read and written.</param>
	/// <param name="duration">The time it took.</param>
	/// <param name="errorType">Names what went wrong first, when something did.</param>
	public static void EndTransfer(Activity? span, string direction, long bytes, TimeSpan duration, string? errorType)
	{
		TagList tags = new() { { DIRECTION, direction } };
		_ = span?.SetTag(DIRECTION, direction).SetTag("ssh.sftp.transfer.bytes", bytes);

		if (errorType is not null)
		{
			tags.Add(ERROR_TYPE, errorType);
			_ = span?.SetTag(ERROR_TYPE, errorType).SetStatus(ActivityStatusCode.Error);
		}

		TransferDuration.Record(duration.TotalSeconds, tags);

		if (span is not null)
		{
			Activity? current = Activity.Current;
			span.Dispose();
			Activity.Current = current;
		}
	}

	private static string Known(byte type) => type switch
	{
		SshSftpPacketTypes.OPEN => "open",
		SshSftpPacketTypes.CLOSE => "close",
		SshSftpPacketTypes.READ => "read",
		SshSftpPacketTypes.WRITE => "write",
		SshSftpPacketTypes.LSTAT => "lstat",
		SshSftpPacketTypes.FSTAT => "fstat",
		SshSftpPacketTypes.SETSTAT => "setstat",
		SshSftpPacketTypes.FSETSTAT => "fsetstat",
		SshSftpPacketTypes.OPENDIR => "opendir",
		SshSftpPacketTypes.READDIR => "readdir",
		SshSftpPacketTypes.REMOVE => "remove",
		SshSftpPacketTypes.MKDIR => "mkdir",
		SshSftpPacketTypes.RMDIR => "rmdir",
		SshSftpPacketTypes.REALPATH => "realpath",
		SshSftpPacketTypes.STAT => "stat",
		SshSftpPacketTypes.RENAME => "rename",
		SshSftpPacketTypes.READLINK => "readlink",
		SshSftpPacketTypes.SYMLINK => "symlink",
		SshSftpPacketTypes.LINK => "link",
		SshSftpPacketTypes.BLOCK => "block",
		SshSftpPacketTypes.UNBLOCK => "unblock",
		SshSftpPacketTypes.EXTENDED => "extended",
		_ => OTHER,
	};
}
