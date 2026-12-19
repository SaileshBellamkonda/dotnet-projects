// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the operation transcript is experimental; NetTiller.Core implements it

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The transcript of one lease: it redacts and masks each message, and hands it to the recorder that command-line sessions use, in the order the messages were recorded.
/// </summary>
/// <remarks>
/// <see cref="IOperationTranscript.Record"/> does not wait for the sink, so the appends are chained: each starts when the one before it ended. The runner waits for the chain at the end of an operation, and the end of the lease
/// waits for it before the transcript is closed.
/// </remarks>
internal sealed class OperationTranscript : IAsyncDisposable
{
	/// <summary>The most characters of an entry; a sink can cut further.</summary>
	internal const int MAX_ENTRY_CHARS = 1024 * 1024;

	private readonly SessionTranscriptRecorder _recorder;

	private readonly IPayloadRedactor _redactor;

	// The masking of the secrets over whatever the redactor of the protocol returned: it parses the payload again, so a secret that the format escapes is found.
	private readonly NameBasedPayloadRedactor _secretPass;

	private readonly SecretMasker _secrets;

	private readonly string _protocol;

	private readonly bool _envelopeOnly;

	private readonly TimeSpan _closeLimit;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	private readonly Lock _order = new();

	private Task _last = Task.CompletedTask;

	internal OperationTranscript(
		SessionTranscriptRecorder recorder,
		IPayloadRedactor redactor,
		SecretMasker secrets,
		string protocol,
		bool envelopeOnly,
		TimeSpan closeLimit,
		TimeProvider timeProvider,
		ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(recorder);
		ArgumentNullException.ThrowIfNull(redactor);
		ArgumentNullException.ThrowIfNull(secrets);
		ArgumentNullException.ThrowIfNull(protocol);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(logger);

		_recorder = recorder;
		_redactor = redactor;
		_secrets = secrets;
		_secretPass = NameBasedPayloadRedactor.ForSecretsOnly(secrets, logger);
		_protocol = protocol;
		_envelopeOnly = envelopeOnly;
		_closeLimit = closeLimit;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <summary>Gets whether the transcript could not be kept.</summary>
	internal bool HasFailed => _recorder.HasFailed;

	private Task Last
	{
		get
		{
			lock (_order)
			{
				return _last;
			}
		}
	}

	/// <summary>Gets the handle of one operation of the lease.</summary>
	/// <param name="operationName">The name of the operation, which every entry of the handle carries.</param>
	/// <returns>The handle.</returns>
	internal IOperationTranscript For(string operationName) => new Handle(this, operationName);

	/// <summary>Throws the fixed failure when the transcript could not be kept.</summary>
	/// <exception cref="NetTillerException">The transcript could not be kept.</exception>
	internal void ThrowIfFailed()
	{
		if (HasFailed)
		{
			throw new NetTillerException(SessionTranscriptRecorder.FAILURE_MESSAGE);
		}
	}

	/// <summary>Waits until what was recorded has reached the sinks.</summary>
	/// <returns>A task that completes then. It does not throw.</returns>
	internal Task FlushAsync() => Last;

	/// <summary>Records that the work of an operation failed, as the one-line sanitized description of the failure.</summary>
	/// <param name="operationName">The name of the operation.</param>
	/// <param name="failure">The failure.</param>
	/// <param name="classifier">The classifier of failures that are not NetTiller failures, or <see langword="null"/>.</param>
	/// <returns>A task that completes when the event reached the sinks. It does not throw.</returns>
	internal Task RecordFailureAsync(string operationName, Exception failure, IFailureClassifier? classifier)
	{
		Append(TranscriptDirection.Error, _secrets.Mask(DeviceExceptionSanitizer.DescribeMasked(failure, classifier, _secrets.Mask).ToString()), correlation: null, operationName);
		return FlushAsync();
	}

	/// <summary>Closes the transcript after what was recorded, within the close timeout. It does not throw.</summary>
	/// <returns>A task that completes when the transcript is closed, or when the time is up.</returns>
	public async ValueTask DisposeAsync()
	{
		try
		{
			await CloseAsync().WaitAsync(_closeLimit, _timeProvider).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			TelemetryLog.TranscriptUnavailable(_logger, _recorder.SessionId, TranscriptFailureCause.Close, nameof(TimeoutException));
		}
	}

	private async Task CloseAsync()
	{
		await Last.ConfigureAwait(false);
		await _recorder.DisposeAsync().ConfigureAwait(false);
	}

	private void Record(string operationName, TranscriptDirection direction, OperationPayload payload, string? correlation) =>
		Append(direction, BodyOf(operationName, direction, payload), correlation is null ? null : _secrets.Mask(correlation), operationName);

	// The body redacted by the redactor of the protocol and then masked for every secret, or the envelope only: how long the body was.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever goes wrong, the body is left out; the raw payload must never reach a sink.")]
	private string BodyOf(string operationName, TranscriptDirection direction, OperationPayload payload)
	{
		if (!_envelopeOnly)
		{
			try
			{
				PayloadRedactionContext context = new(_protocol, operationName, direction == TranscriptDirection.Write);
				if (_redactor.Redact(payload, context) is { IsWithheld: false } redacted && _secretPass.Redact(redacted, context) is { IsWithheld: false } masked)
				{
					return masked.Content;
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The exception is neither recorded nor logged: its message can quote the body.
				_ = ex;
			}
		}

		return OperationPayload.Withheld(Encoding.UTF8.GetByteCount(payload.Content ?? string.Empty)).Content;
	}

	private void Append(TranscriptDirection direction, string text, string? correlation, string operationName)
	{
		int? originalLength = null;
		if (text.Length > MAX_ENTRY_CHARS)
		{
			originalLength = text.Length;
			text = TranscriptNdjson.CutWithoutSplittingAPair(text, MAX_ENTRY_CHARS);
		}

		TaskCompletionSource appended = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TranscriptEntry entry;
		Task previous;
		lock (_order)
		{
			// The time is taken with the place in the chain, so the offsets of the entries never go back.
			entry = new TranscriptEntry(_recorder.Elapsed, direction, text) { Correlation = correlation, Operation = operationName, OriginalLength = originalLength };
			previous = _last;
			_last = appended.Task;
		}

		// Started outside the lock, so no code of a sink runs under it. The task it hands on is the completion source's, which the chain waits for.
		_ = AppendAfterAsync(previous, entry, appended);
	}

	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task is that of the entry before, of this transcript; it captures no context.")]
	private async Task AppendAfterAsync(Task previous, TranscriptEntry entry, TaskCompletionSource appended)
	{
		try
		{
			await previous.ConfigureAwait(false);
			await _recorder.MessageAsync(entry).ConfigureAwait(false);
		}
		finally
		{
			appended.SetResult();
		}
	}

	// The checks of the arguments, which hold whether anything is recorded or not.
	private static void Check(TranscriptDirection direction, OperationPayload payload)
	{
		ArgumentNullException.ThrowIfNull(payload);
		if (direction is not (TranscriptDirection.Write or TranscriptDirection.Read))
		{
			throw new ArgumentOutOfRangeException(nameof(direction), direction, "A message is a write or a read.");
		}
	}

	private sealed class Handle(OperationTranscript transcript, string operationName) : IOperationTranscript
	{
		public bool IsRecording => true;

		public void Record(TranscriptDirection direction, OperationPayload payload, string? correlation = null)
		{
			Check(direction, payload);
			transcript.ThrowIfFailed();
			transcript.Record(operationName, direction, payload, correlation);
		}

		public void RecordError(string correlation, NetTillerFailureKind kind)
		{
			ArgumentNullException.ThrowIfNull(correlation);
			transcript.ThrowIfFailed();
			transcript.Append(TranscriptDirection.Error, kind.ToString(), transcript._secrets.Mask(correlation), operationName);
		}
	}

	/// <summary>
	/// The handle of a lease without a transcript.
	/// </summary>
	internal sealed class None : IOperationTranscript
	{
		internal static None Instance { get; } = new();

		public bool IsRecording => false;

		public void Record(TranscriptDirection direction, OperationPayload payload, string? correlation = null) => Check(direction, payload);

		public void RecordError(string correlation, NetTillerFailureKind kind) => ArgumentNullException.ThrowIfNull(correlation);
	}
}
