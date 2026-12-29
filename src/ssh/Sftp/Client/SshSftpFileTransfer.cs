// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Moves one file, with several requests outstanding.</summary>
/// <remarks>
/// <para>
/// A transfer holds at most as many pieces as the client has requests outstanding, so its memory is bounded whatever the
/// size of the file. Data is written and confirmed in the order of the file: what a failure reports as confirmed has no
/// gap.
/// </para>
/// <para>
/// Before a partial target is continued its length is held against the size of the source, and its content against that
/// of the source: all of it where the server offers <c>check-file</c>, else its last <see cref="COMPARED"/> bytes, which
/// are read. What differs or cannot be compared is not continued: the transfer starts again.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.3, 6.4 and 6.8; draft-ietf-secsh-filexfer-extensions-00
/// section 3.
/// </para>
/// </remarks>
internal sealed partial class SshSftpFileTransfer
{
	// How much of the end of a partial target is compared when the server cannot compare the whole of it.
	private const int COMPARED = 65536;

	private const string TOO_LONG = "The file is longer than a download takes.";

	private static readonly SshSftpOpenRequest Reading = new() { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting };

	private static readonly SshSftpOpenRequest Replacing = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.CreateOrTruncate };

	private static readonly SshSftpOpenRequest Continuing = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.OpenOrCreate };

	private readonly SshSftpClient _client;
	private readonly SshSftpSession _session;
	private readonly SshSftpServerFeatures _features;
	private readonly SshSftpClientOptions _settings;

	public SshSftpFileTransfer(SshSftpClient client, SshSftpSession session, SshSftpServerFeatures features, SshSftpClientOptions settings)
	{
		_client = client;
		_session = session;
		_features = features;
		_settings = settings;
	}

	/// <summary>Copies a remote file into a stream, which to resume has to be readable and seekable.</summary>
	/// <returns>The length of the file.</returns>
	public Task<long> DownloadAsync(
		string remotePath,
		Stream destination,
		bool resume,
		long? limit,
		IProgress<SshSftpProgress>? progress,
		CancellationToken cancellationToken)
	{
		Meter meter = new(remotePath, progress, SshSftpClientTelemetry.DOWNLOAD);

		return MeasureAsync(meter, () => CopyDownAsync(remotePath, destination, resume, limit, meter, cancellationToken));
	}

	private async Task<long> CopyDownAsync(
		string remotePath,
		Stream destination,
		bool resume,
		long? limit,
		Meter meter,
		CancellationToken cancellationToken)
	{
		try
		{
			ReadOnlyMemory<byte> handle = await _client.OpenHandleAsync(new SshSftpOpenMessage(0, remotePath, Reading), cancellationToken).ConfigureAwait(false);

			try
			{
				meter.Total = await SizeAsync(handle, cancellationToken).ConfigureAwait(false);

				if (meter.Total > limit)
				{
					throw meter.Failed(TOO_LONG);
				}

				if (resume)
				{
					meter.Confirmed = await ContinueDownloadAsync(handle, destination, meter, cancellationToken).ConfigureAwait(false);
				}

				await ReceiveAsync(handle, destination, meter, limit, cancellationToken).ConfigureAwait(false);

				// A file may have grown, but one that ends before its size is not all there.
				if (meter.Confirmed < meter.Total)
				{
					throw meter.Failed("The server ended the file before the size it gave.");
				}

				meter.Finish();

				return meter.Confirmed;
			}
			finally
			{
				await CloseAsync(handle, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (SshSftpException failure)
		{
			throw meter.Failed("The file could not be downloaded.", failure);
		}
	}

	/// <summary>Copies a stream, from where it is, into a remote file.</summary>
	/// <param name="source">The data; seekable to resume.</param>
	/// <param name="path">The file that is written.</param>
	/// <param name="shownPath">The name progress and failures give, which is another when the file is renamed later.</param>
	/// <param name="resume">Whether the file is continued.</param>
	/// <param name="progress">Told how far the transfer is.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The length of the file.</returns>
	public Task<long> UploadAsync(
		Stream source,
		string path,
		string shownPath,
		bool resume,
		IProgress<SshSftpProgress>? progress,
		CancellationToken cancellationToken)
	{
		Meter meter = new(shownPath, progress, SshSftpClientTelemetry.UPLOAD);

		return MeasureAsync(meter, () => CopyUpAsync(source, path, resume, meter, cancellationToken));
	}

	// Every file that is moved is one span and one measurement, however it ends.
	private static async Task<long> MeasureAsync(Meter meter, Func<Task<long>> copy)
	{
		using Activity? span = SshSftpClientTelemetry.StartTransfer(meter.Direction);
		long started = Stopwatch.GetTimestamp();
		Exception? failed = null;

		try
		{
			return await copy().ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			failed = failure;

			throw;
		}
		finally
		{
			SshSftpClientTelemetry.EndTransfer(span, meter.Direction, meter.Moved, Stopwatch.GetElapsedTime(started), failed);
		}
	}

	private async Task<long> CopyUpAsync(Stream source, string path, bool resume, Meter meter, CancellationToken cancellationToken)
	{
		long start = source.CanSeek ? source.Position : 0;
		meter.Total = source.CanSeek ? source.Length - start : null;

		try
		{
			ReadOnlyMemory<byte> handle = await _client.OpenHandleAsync(new SshSftpOpenMessage(0, path, resume ? Continuing : Replacing), cancellationToken).ConfigureAwait(false);
			bool open = true;

			try
			{
				if (resume)
				{
					long? held = await SizeAsync(handle, cancellationToken).ConfigureAwait(false);

					if (held > meter.Total)
					{
						throw meter.Failed("The file on the server is longer than the source.");
					}

					if (held is long there && await IsStartOfFileAsync(path, source, start, there, cancellationToken).ConfigureAwait(false))
					{
						meter.Confirmed = there;
					}
					else
					{
						open = false;
						await CloseAsync(handle, cancellationToken).ConfigureAwait(false);
						handle = await _client.OpenHandleAsync(new SshSftpOpenMessage(0, path, Replacing), cancellationToken).ConfigureAwait(false);
						open = true;
					}

					source.Position = start + meter.Confirmed;
				}

				await SendAsync(handle, source, meter, cancellationToken).ConfigureAwait(false);
				open = false;

				// A close that fails can mean that what was written is lost.
				SshSftpStatusMessage? closed = await _session.CloseReplyAsync(_session.PostClose(handle)).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);

				if (closed is null)
				{
					throw meter.Failed("The server did not confirm that the file was closed, so what was written may be lost.");
				}

				if (closed.Code != SshSftpStatusCode.Ok)
				{
					throw SshSftpReplies.Failed(closed);
				}

				meter.Finish();

				return meter.Confirmed;
			}
			finally
			{
				if (open)
				{
					await CloseAsync(handle, cancellationToken).ConfigureAwait(false);
				}
			}
		}
		catch (SshSftpException failure)
		{
			throw meter.Failed("The file could not be uploaded.", failure);
		}
	}

	/// <summary>Gets a value that says whether a file of the server is known to hold what a local stream holds.</summary>
	/// <param name="path">The file of the server.</param>
	/// <param name="local">The local file, which is seekable.</param>
	/// <param name="progress">Told the end of the transfer that is not needed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="false"/> also when the server cannot compare. The stream is left where it was.</returns>
	public async Task<bool> HoldsAsync(string path, Stream local, IProgress<SshSftpProgress>? progress, CancellationToken cancellationToken)
	{
		if (!_features.Offers(SshSftpKnownExtensions.CHECK_FILE))
		{
			return false;
		}

		long length = local.Length;
		long position = local.Position;
		// Nothing is moved here; the meter only tells that the whole file is in place.
		Meter meter = new(path, progress, SshSftpClientTelemetry.UPLOAD) { Total = length };

		try
		{
			ReadOnlyMemory<byte> handle = await _client.OpenHandleAsync(new SshSftpOpenMessage(0, path, Reading), cancellationToken).ConfigureAwait(false);

			try
			{
				if (await SizeAsync(handle, cancellationToken).ConfigureAwait(false) != length
					|| !await IsStartOfAsync(handle, local, 0, length, cancellationToken).ConfigureAwait(false))
				{
					return false;
				}
			}
			finally
			{
				local.Position = position;
				await CloseAsync(handle, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (SshSftpException failure) when (failure.Status is SshSftpStatusCode.NoSuchFile or SshSftpStatusCode.NoSuchPath)
		{
			return false;
		}
		catch (SshSftpException failure)
		{
			throw meter.Failed("The file could not be compared.", failure);
		}

		meter.Advance(length);

		return true;
	}

	// A cancelled caller is not kept waiting for the reply.
	private async ValueTask CloseAsync(ReadOnlyMemory<byte> handle, CancellationToken cancellationToken)
	{
		SshSftpPendingRequest? close = _session.PostClose(handle);

		if (!cancellationToken.IsCancellationRequested)
		{
			_ = await _session.CloseReplyAsync(close).ConfigureAwait(false);
		}
	}

	private async ValueTask<long?> SizeAsync(ReadOnlyMemory<byte> handle, CancellationToken cancellationToken)
	{
		SshSftpHandleMessage request = new(0, SshSftpPacketTypes.FSTAT, handle);
		SshSftpPendingRequest pending = await PostAsync(request, cancellationToken).ConfigureAwait(false);

		// A server that does not say leaves the size unknown.
		return await pending.Reply.ConfigureAwait(false) is SshSftpAttributesMessage { Attributes.Size: ulong size } && size <= long.MaxValue
			? (long)size
			: null;
	}

	private ValueTask<SshSftpPendingRequest> PostAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken) =>
		_session.PostAsync(request, abandoned: null, admit: null, cancellationToken);

	// Where the download goes on: after what is there when that can be the start of the file, else at its beginning.
	private async ValueTask<long> ContinueDownloadAsync(ReadOnlyMemory<byte> handle, Stream destination, Meter meter, CancellationToken cancellationToken)
	{
		long held = destination.Length;

		if (held > meter.Total)
		{
			throw meter.Failed("What is there is longer than the file on the server.");
		}

		// Without the size nothing says that what is there is a start of the file.
		if (held > 0 && (meter.Total is null
			|| !await IsStartOfAsync(handle, destination, 0, held, cancellationToken).ConfigureAwait(false)))
		{
			destination.SetLength(0);
			held = 0;
		}

		destination.Position = held;

		return held;
	}

	// Whether the first bytes of an open file are those of a local stream. Nothing there is the start of anything.
	private async ValueTask<bool> IsStartOfAsync(
		ReadOnlyMemory<byte> handle,
		Stream local,
		long start,
		long length,
		CancellationToken cancellationToken)
	{
		if (length == 0)
		{
			return true;
		}

		return _features.Offers(SshSftpKnownExtensions.CHECK_FILE)
			? await SshSftpContentCheck.MatchesAsync(_session, SshSftpContentCheck.OfHandle(handle, length), local, start, length, cancellationToken).ConfigureAwait(false)
			: await EndsAlikeAsync(handle, local, start, length, cancellationToken).ConfigureAwait(false);
	}

	// The same for the file at a path, which an upload has open for writing only.
	private async ValueTask<bool> IsStartOfFileAsync(string path, Stream local, long start, long length, CancellationToken cancellationToken)
	{
		if (length == 0)
		{
			return true;
		}

		if (_features.Offers(SshSftpKnownExtensions.CHECK_FILE))
		{
			return await SshSftpContentCheck.MatchesAsync(_session, SshSftpContentCheck.OfPath(path, length), local, start, length, cancellationToken).ConfigureAwait(false);
		}

		ReadOnlyMemory<byte> handle;

		try
		{
			handle = await _client.OpenHandleAsync(new SshSftpOpenMessage(0, path, Reading), cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException)
		{
			// What cannot be read back cannot be compared.
			return false;
		}

		try
		{
			return await EndsAlikeAsync(handle, local, start, length, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await CloseAsync(handle, cancellationToken).ConfigureAwait(false);
		}
	}

	// Reads the last bytes of the range from the server and holds them against the local ones.
	private async ValueTask<bool> EndsAlikeAsync(
		ReadOnlyMemory<byte> handle,
		Stream local,
		long start,
		long length,
		CancellationToken cancellationToken)
	{
		byte[] held = new byte[(int)Math.Min(length, COMPARED)];
		long from = length - held.Length;
		local.Position = start + from;
		await local.ReadExactlyAsync(held, cancellationToken).ConfigureAwait(false);
		int empty = 0;

		for (int compared = 0; compared < held.Length;)
		{
			int asked = Math.Min(held.Length - compared, _settings.RequestLength);
			SshSftpPendingRequest read = await ReadAsync(handle, from + compared, asked, cancellationToken).ConfigureAwait(false);

			if (await read.Reply.ConfigureAwait(false) is not SshSftpDataMessage data
				|| !data.Data.Span.SequenceEqual(held.AsSpan(compared, data.Data.Length))
				|| (data.Data.IsEmpty && ++empty >= _settings.EmptyReplyLimit))
			{
				return false;
			}

			compared += data.Data.Length;
		}

		return true;
	}

	/// <summary>How far one transfer is.</summary>
	private sealed class Meter
	{
		private readonly string _path;
		private readonly IProgress<SshSftpProgress>? _progress;
		private long _told = -1;

		public Meter(string path, IProgress<SshSftpProgress>? progress, string direction)
		{
			_path = path;
			_progress = progress;
			Direction = direction;
		}

		/// <summary>Gets <c>upload</c> or <c>download</c>.</summary>
		public string Direction { get; }

		/// <summary>Gets the bytes this transfer put in place, without those that were there before it.</summary>
		public long Moved { get; private set; }

		public long? Total { get; set; }

		/// <summary>Gets or sets the bytes from the start of the file that are in place.</summary>
		public long Confirmed { get; set; }

		public void Advance(long to)
		{
			Moved += to - Confirmed;
			SshSftpClientTelemetry.CountBytes(Direction, to - Confirmed);
			Confirmed = to;
			Tell();
		}

		/// <summary>Tells the end, also of a file that needed no request.</summary>
		public void Finish()
		{
			if (_told != Confirmed)
			{
				Tell();
			}
		}

		public SshSftpTransferException Failed(string message, Exception? cause = null) =>
			new(message, cause) { RemotePath = _path, ConfirmedLength = Confirmed };

		private void Tell()
		{
			_told = Confirmed;
			_progress?.Report(new SshSftpProgress(_path, Confirmed, Total));
		}
	}
}
