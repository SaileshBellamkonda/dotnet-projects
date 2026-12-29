// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>What the reads and writes of one open file add up to, from the first of them until the file is closed.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshSftpServerTransfer
{
	/// <summary>Names a file that was still open when its session ended.</summary>
	public const string ABANDONED = "abandoned";

	private readonly Activity? _span = SshSftpServerTelemetry.StartTransfer();
	private readonly long _started = Stopwatch.GetTimestamp();
	private bool _reads;
	private bool _writes;
	private long _bytes;
	private string? _errorType;

	/// <summary>Notes that the client asked to read, whether or not it gets anything.</summary>
	public void Reading() => _reads = true;

	/// <summary>Notes that the client asked to write, whether or not anything is written.</summary>
	public void Writing() => _writes = true;

	public void Moved(string direction, long count)
	{
		_bytes += count;
		SshSftpServerTelemetry.CountBytes(direction, count);
	}

	/// <summary>Keeps the first thing that went wrong.</summary>
	public void Failed(string errorType) => _errorType ??= errorType;

	/// <summary>Ends the span and records the duration; it is called once.</summary>
	public void End() => SshSftpServerTelemetry.EndTransfer(
		_span,
		_reads && _writes ? "both" : _writes ? SshSftpServerTelemetry.UPLOAD : SshSftpServerTelemetry.DOWNLOAD,
		_bytes,
		Stopwatch.GetElapsedTime(_started),
		_errorType);
}
