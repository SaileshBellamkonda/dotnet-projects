// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace GoldBull.Ssh.Recording;

// The recording of one session, written to the storage of its recorder.
// Specification: RFC 4251 section 5.
public sealed partial class SshSessionRecorder
{
	/// <summary>One recording: its current part and the tip of its chain.</summary>
	/// <remarks>Specification: none (GoldBull design).</remarks>
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The gate has no wait handle to release, and disposing it would strand a waiting call.")]
	private sealed class SshSessionRecording(SshSessionRecorder recorder, SshRecordingContext session, string id, DateTimeOffset started) : ISshSessionRecording
	{
		private readonly SemaphoreSlim _gate = new(1, 1);
		private readonly long _start = recorder._time.GetTimestamp();
		private readonly byte[] _previous = new byte[SshRecordingFormat.HASH_LENGTH];
		private Stream? _part;
		private int _number;
		private long _length;
		private long _frames;
		private bool _failed;
		private bool _closed;

		public bool RecordsInput => recorder._options.RecordInput;

		public bool RecordsUnechoedInput => recorder._options.RecordInput && recorder._options.RecordUnechoedInput;

		/// <summary>Gets whether every part has room for its header and a frame.</summary>
		public bool Fits
		{
			get
			{
				// A later header is the larger one, for the hash it carries.
				int header = SshRecordingEncoding.Header(session, id, started, 2, _previous).Length;

				return header - SshRecordingFormat.HEADER_PREFIX_LENGTH - SshRecordingFormat.HASH_LENGTH <= SshRecordingFormat.MAXIMUM_METADATA
					&& header + SshRecordingFormat.FRAME_OVERHEAD + SshRecordingFormat.MAXIMUM_FIXED_PAYLOAD <= recorder._options.MaximumPartBytes;
			}
		}

		public async ValueTask OpenAsync(CancellationToken cancellationToken) => await NextPartAsync(cancellationToken).ConfigureAwait(false);

		/// <summary>Removes what a start that did not succeed left behind, as far as the storage still allows.</summary>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The storage may have failed already; an empty part may stay.")]
		[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "The start has failed already, and that is what is reported.")]
		public async ValueTask DiscardAsync()
		{
			_closed = true;
			recorder._running.TryRemove(id, out _);
			await ReleaseAsync().ConfigureAwait(false);

			if (_number > 0)
			{
				try
				{
					await recorder._storage!.DeletePartAsync(PartName(id, _number)).ConfigureAwait(false);
				}
				catch (Exception)
				{
				}
			}
		}

		public ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			WriteDataAsync(SshRecordingFrameKind.Output, data, cancellationToken);

		public ValueTask WriteInputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			RecordsInput ? WriteDataAsync(SshRecordingFrameKind.Input, data, cancellationToken) : ValueTask.CompletedTask;

		public ValueTask WriteResizeAsync(uint columns, uint rows, CancellationToken cancellationToken = default)
		{
			byte[] payload = new byte[2 * sizeof(uint)];
			BinaryPrimitives.WriteUInt32BigEndian(payload, columns);
			BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(sizeof(uint)), rows);

			return WriteAsync(() => AppendWholeAsync(SshRecordingFrameKind.Resize, payload), cancellationToken);
		}

		public ValueTask WriteExitStatusAsync(uint exitStatus, CancellationToken cancellationToken = default)
		{
			byte[] payload = new byte[sizeof(uint)];
			BinaryPrimitives.WriteUInt32BigEndian(payload, exitStatus);

			return WriteAsync(() => AppendWholeAsync(SshRecordingFrameKind.ExitStatus, payload), cancellationToken);
		}

		public ValueTask WriteExitSignalAsync(string signalName, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(signalName);

			byte[] name = Encoding.UTF8.GetBytes(signalName);
			int length = Math.Min(name.Length, SshRecordingFormat.MAXIMUM_SIGNAL_LENGTH);
			byte[] payload = new byte[sizeof(uint) + length];
			BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)length);
			name.AsSpan(0, length).CopyTo(payload.AsSpan(sizeof(uint)));

			return WriteAsync(() => AppendWholeAsync(SshRecordingFrameKind.ExitSignal, payload), cancellationToken);
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A storage is a plug-in; a recording that cannot be completed says so in the audit events.")]
		public async ValueTask DisposeAsync()
		{
			await _gate.WaitAsync().ConfigureAwait(false);

			try
			{
				if (_closed)
				{
					return;
				}

				_closed = true;

				if (_failed)
				{
					return;
				}

				try
				{
					byte[] count = new byte[sizeof(ulong)];
					BinaryPrimitives.WriteUInt64BigEndian(count, (ulong)_frames);
					await AppendWholeAsync(SshRecordingFrameKind.End, count).ConfigureAwait(false);
					await _part!.DisposeAsync().ConfigureAwait(false);
					_part = null;
				}
				catch (Exception exception)
				{
					await ReleaseAsync().ConfigureAwait(false);
					_ = await recorder.AuditAsync(session, id, "fail", SshAuditOutcome.Failure, error: exception.GetType().Name).ConfigureAwait(false);

					return;
				}

				Dictionary<string, string> properties = new(StringComparer.Ordinal)
				{
					["hash"] = Convert.ToHexStringLower(_previous),
					["frames"] = (_frames - 1).ToString(CultureInfo.InvariantCulture),
					["parts"] = _number.ToString(CultureInfo.InvariantCulture),
				};
				_ = await recorder.AuditAsync(session, id, "stop", SshAuditOutcome.Success, properties: properties).ConfigureAwait(false);
			}
			finally
			{
				recorder._running.TryRemove(id, out _);
				_gate.Release();
			}
		}

		private ValueTask WriteDataAsync(SshRecordingFrameKind kind, ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
			WriteAsync(() => AppendSplitAsync(kind, data), cancellationToken);

		// One call at a time, in the order they arrive. A failure of the storage is one of the whole recording.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A storage is a plug-in; any failure of it is one of the recording.")]
		private async ValueTask WriteAsync(Func<ValueTask> append, CancellationToken cancellationToken)
		{
			await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				ObjectDisposedException.ThrowIf(_closed, this);
				Exception? failure = null;

				if (!_failed)
				{
					try
					{
						await append().ConfigureAwait(false);

						return;
					}
					catch (Exception exception)
					{
						failure = exception;
						_failed = true;
						await ReleaseAsync().ConfigureAwait(false);
						_ = await recorder.AuditAsync(session, id, "fail", SshAuditOutcome.Failure, error: exception.GetType().Name).ConfigureAwait(false);
					}
				}

				if (!recorder._options.ContinueUnrecorded)
				{
					throw new SshRecordingException("The recording cannot be written.", failure);
				}
			}
			finally
			{
				_gate.Release();
			}
		}

		// Output or input, over as many frames and parts as it takes.
		private async ValueTask AppendSplitAsync(SshRecordingFrameKind kind, ReadOnlyMemory<byte> data)
		{
			while (!data.IsEmpty)
			{
				long room = recorder._options.MaximumPartBytes - _length - SshRecordingFormat.FRAME_OVERHEAD;

				if (room < 1)
				{
					await NextPartAsync(CancellationToken.None).ConfigureAwait(false);

					continue;
				}

				int count = (int)Math.Min(Math.Min(room, SshRecordingFormat.MAXIMUM_PAYLOAD), data.Length);
				await AppendAsync(kind, data[..count]).ConfigureAwait(false);
				data = data[count..];
			}
		}

		private async ValueTask AppendWholeAsync(SshRecordingFrameKind kind, ReadOnlyMemory<byte> payload)
		{
			if (_length + SshRecordingFormat.FRAME_OVERHEAD + payload.Length > recorder._options.MaximumPartBytes)
			{
				await NextPartAsync(CancellationToken.None).ConfigureAwait(false);
			}

			await AppendAsync(kind, payload).ConfigureAwait(false);
		}

		// A write that has started is not cancelled: half a frame would break the chain.
		private async ValueTask AppendAsync(SshRecordingFrameKind kind, ReadOnlyMemory<byte> payload)
		{
			int length = SshRecordingFormat.FRAME_OVERHEAD + payload.Length;
			byte[] frame = ArrayPool<byte>.Shared.Rent(length);

			try
			{
				ulong offset = (ulong)(recorder._time.GetElapsedTime(_start).Ticks / TimeSpan.TicksPerMicrosecond);
				SshRecordingEncoding.Frame(frame.AsSpan(0, length), kind, offset, payload.Span, _previous);
				await _part!.WriteAsync(frame.AsMemory(0, length), CancellationToken.None).ConfigureAwait(false);
				await _part.FlushAsync(CancellationToken.None).ConfigureAwait(false);
				frame.AsSpan(length - SshRecordingFormat.HASH_LENGTH, SshRecordingFormat.HASH_LENGTH).CopyTo(_previous);
				_length += length;
				_frames++;
			}
			finally
			{
				// It held what the session showed or was told.
				ArrayPool<byte>.Shared.Return(frame, clearArray: true);
			}
		}

		private async ValueTask NextPartAsync(CancellationToken cancellationToken)
		{
			int number = _number + 1;
			byte[] header = SshRecordingEncoding.Header(session, id, started, number, number == 1 ? [] : _previous);
			Stream next = await recorder._storage!.CreatePartAsync(PartName(id, number), cancellationToken).ConfigureAwait(false);
			Stream? last = _part;
			_part = next;
			_number = number;

			if (last is not null)
			{
				await last.DisposeAsync().ConfigureAwait(false);
			}

			await next.WriteAsync(header, CancellationToken.None).ConfigureAwait(false);
			await next.FlushAsync(CancellationToken.None).ConfigureAwait(false);
			header.AsSpan(header.Length - SshRecordingFormat.HASH_LENGTH).CopyTo(_previous);
			_length = header.Length;
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The part is given up; its storage has failed or is not needed.")]
		[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
		private async ValueTask ReleaseAsync()
		{
			try
			{
				if (_part is not null)
				{
					await _part.DisposeAsync().ConfigureAwait(false);
				}
			}
			catch (Exception)
			{
			}

			_part = null;
		}
	}
}
