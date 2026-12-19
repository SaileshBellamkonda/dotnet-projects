// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// The transcript of one session in files: serializes appends, rotates between files, enforces the bounds, and turns every failure of the store into a disabled transcript instead of an exception.
/// </summary>
/// <remarks>
/// <para>
/// One gate serializes appends and disposal. Under it, an entry is serialized into a buffer first and written second, so the size of the file is known before the entry is written and an entry is never split between
/// two files. All state is touched under the gate only; the flag that disables the transcript is also read without it, as a cheap first check.
/// </para>
/// </remarks>
internal sealed class FileSessionTranscript : ISessionTranscript, ISessionTranscriptFaults
{
	private readonly TranscriptSessionInfo _session;

	private readonly SessionTranscriptFileOptions _options;

	private readonly int _entryCharLimit;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger? _logger;

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "An append that still waits for the gate must find it usable after the transcript was disposed; a semaphore whose wait handle nobody asked for holds no unmanaged resource.")]
	private readonly SemaphoreSlim _gate = new(1, 1);

	private readonly ArrayBufferWriter<byte> _entryBuffer = new(1024);

	private readonly ArrayBufferWriter<byte> _metaBuffer = new(512);

	private readonly Utf8JsonWriter _json;

	private FileStream? _stream;

	private string? _stamp;

	private int _segment;

	private long _segmentBytes;

	private volatile bool _stopped;

	private volatile bool _faulted;

	private TranscriptFailureCause _phase = TranscriptFailureCause.Write;

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="FileSessionTranscript"/> class.</summary>
	/// <param name="session">The session.</param>
	/// <param name="options">The options of the sink.</param>
	/// <param name="entryCharLimit">The most characters of the text of an entry that fit a file.</param>
	/// <param name="timeProvider">The clock of the file names.</param>
	/// <param name="logger">The logger of the reports, or <see langword="null"/>.</param>
	internal FileSessionTranscript(TranscriptSessionInfo session, SessionTranscriptFileOptions options, int entryCharLimit, TimeProvider timeProvider, ILogger? logger)
	{
		_session = session;
		_options = options;
		_entryCharLimit = entryCharLimit;
		_timeProvider = timeProvider;
		_logger = logger;
		_json = new Utf8JsonWriter(_entryBuffer);
	}

	/// <inheritdoc/>
	public bool IsFaulted => _faulted;

	/// <inheritdoc/>
	public async ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
	{
		if (_stopped)
		{
			return;
		}

		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (!_stopped)
			{
				await AppendUnderGateAsync(entry).ConfigureAwait(false);
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A transcript is best effort: closing it must never fail the session.")]
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync().ConfigureAwait(false);
		try
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_stopped = true;
			try
			{
				await CloseSegmentAsync().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				Report(TranscriptFailureCause.Close, ex);
			}

			_json.Dispose();
		}
		finally
		{
			// The gate is not disposed: an append that is still waiting for it must find it usable, and a semaphore that nobody asked a wait handle of holds no unmanaged resource.
			_ = _gate.Release();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure of the store is caught here: it disables the transcript and is reported through IsFaulted, which makes the session fail with a fixed message.")]
	private async ValueTask AppendUnderGateAsync(TranscriptEntry entry)
	{
		_phase = TranscriptFailureCause.Write;
		try
		{
			_entryBuffer.Clear();
			TranscriptNdjson.WriteEntry(_json, _entryBuffer, entry, _entryCharLimit, _session.Kind);
			int length = _entryBuffer.WrittenCount;

			if (_stream is null)
			{
				await OpenSegmentAsync(1).ConfigureAwait(false);
			}
			else if (_segmentBytes + length + TranscriptNdjson.END_MARKER_RESERVE > _options.MaxFileBytes)
			{
				if (_segment >= _options.MaxFilesPerSession)
				{
					await EndAtTheLimitAsync().ConfigureAwait(false);
					return;
				}

				_phase = TranscriptFailureCause.Close;
				await CloseSegmentAsync().ConfigureAwait(false);
				await OpenSegmentAsync(_segment + 1).ConfigureAwait(false);
			}

			// The entry buffer was filled before the header of a new file was written (which uses the other buffer), so it still holds the entry.
			await _stream!.WriteAsync(_entryBuffer.WrittenMemory, CancellationToken.None).ConfigureAwait(false);
			_segmentBytes += length;
			if (entry.Direction is TranscriptDirection.Close or TranscriptDirection.Error)
			{
				await _stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Fault(_phase, ex);
		}
	}

	private async ValueTask OpenSegmentAsync(int segment)
	{
		_phase = TranscriptFailureCause.Directory;
		string root = _options.Directory;
		_ = Directory.CreateDirectory(root);

		_stamp ??= _timeProvider.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
		string name = string.Create(CultureInfo.InvariantCulture, $"{_stamp}-{_session.SessionId:N}-{segment}.ndjson");
		string path = LocalPathGuard.ResolveInsideRoot(root, name);

		_phase = TranscriptFailureCause.Open;
		FileStreamOptions streamOptions = new()
		{
			Mode = FileMode.CreateNew,
			Access = FileAccess.Write,
			Share = FileShare.Read,
			Options = FileOptions.Asynchronous,
			BufferSize = 16 * 1024,
		};

		// Transcripts contain device output: readable by the owner only (Windows uses the ACL of the directory).
		if (!OperatingSystem.IsWindows())
		{
			streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
		}

		FileStream stream = new(path, streamOptions);
		_stream = stream;
		_segment = segment;

		_metaBuffer.Clear();
		TranscriptNdjson.WriteHeader(_json, _metaBuffer, _session, segment);
		await stream.WriteAsync(_metaBuffer.WrittenMemory, CancellationToken.None).ConfigureAwait(false);
		_segmentBytes = _metaBuffer.WrittenCount;
		_phase = TranscriptFailureCause.Write;

		if (_logger is not null)
		{
			TryLog(() => TelemetryLog.TranscriptFileCreated(_logger, _session.SessionId, segment));
		}
	}

	private async ValueTask EndAtTheLimitAsync()
	{
		_metaBuffer.Clear();
		TranscriptNdjson.WriteEnd(_json, _metaBuffer, TranscriptNdjson.END_SIZE_LIMIT);
		await _stream!.WriteAsync(_metaBuffer.WrittenMemory, CancellationToken.None).ConfigureAwait(false);
		_stopped = true;
		await CloseSegmentAsync().ConfigureAwait(false);

		if (_logger is not null)
		{
			TryLog(() => TelemetryLog.TranscriptLimitReached(_logger, _session.SessionId, (long)_options.MaxFileBytes * _options.MaxFilesPerSession, _options.MaxFilesPerSession));
		}
	}

	private async ValueTask CloseSegmentAsync()
	{
		FileStream? stream = _stream;
		_stream = null;
		if (stream is not null)
		{
			await using (stream.ConfigureAwait(false))
			{
				await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
			}

		}
	}

	/// <summary>Disables the transcript after a failure of the store and reports it once.</summary>
	private void Fault(TranscriptFailureCause cause, Exception exception)
	{
		_stopped = true;
		_faulted = true;
		try
		{
			_stream?.Dispose();
		}
		catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException)
		{
			_ = ex;
		}

		_stream = null;
		Report(cause, exception);
	}

	private void Report(TranscriptFailureCause cause, Exception exception)
	{
		if (_logger is null)
		{
			return;
		}

		string exceptionType = DeviceExceptionSanitizer.Describe(exception).ExceptionType;
		TryLog(() => TelemetryLog.TranscriptUnavailable(_logger, _session.SessionId, cause, exceptionType));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A logger that throws must not fail the session.")]
	private static void TryLog(Action log)
	{
		try
		{
			log();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
