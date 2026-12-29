// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Records sessions in the format of <see cref="SshRecordingFormat"/>.
/// </summary>
/// <remarks>
/// <para>
/// A write waits for the storage, so a slow storage holds the session back through the flow control of its channel
/// instead of growing a queue. A recording that is disposed gets its end frame. Recording ids and part names are made by
/// the recorder; no text from the peer is used in them.
/// </para>
/// <para>
/// With an audit recorder, each recording adds events of type <c>recording</c> with its id as the target: the action
/// <c>start</c>, and <c>stop</c> with the hash of the end frame once it is complete, which ties the files to the chain
/// of the audit events. A recording that cannot be written adds the action <c>fail</c>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed partial class SshSessionRecorder : ISshSessionRecorder
{
	private readonly SshRecordingOptions _options;
	private readonly ISshRecordingStorage? _storage;
	private readonly ISshAuditRecorder? _audit;
	private readonly TimeProvider _time;
	private readonly ConcurrentDictionary<string, bool> _running = new(StringComparer.Ordinal);

	/// <summary>Initializes a new instance of the <see cref="SshSessionRecorder"/> class.</summary>
	/// <param name="options">The settings; they are copied.</param>
	/// <param name="audit">Receives the events of the recordings, such as the audit trail of the server.</param>
	/// <param name="timeProvider">The clock of the frames and of retention; the system clock when <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings are turned on and cannot work.</exception>
	public SshSessionRecorder(SshRecordingOptions options, ISshAuditRecorder? audit = null, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options.Copy();

		if (_options.Enabled && _options.Problems() is [string problem, ..])
		{
			throw new ArgumentException(problem, nameof(options));
		}

		_storage = _options.Storage
			?? (string.IsNullOrWhiteSpace(_options.Directory) ? null : new SshRecordingDirectory(_options.Directory));
		_audit = audit;
		_time = timeProvider ?? TimeProvider.System;
	}

	/// <inheritdoc/>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the recording, or <see langword="null"/> when recording is off, or
	/// when the storage fails and sessions go on unrecorded.
	/// </returns>
	/// <exception cref="SshRecordingException">
	/// Thrown when the storage fails and sessions do not go on unrecorded, when the audit pipeline refuses the event of
	/// the start, or when the header of the session does not fit in a part.
	/// </exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A storage is a plug-in; any failure of it is one of the recording.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the recording; a start that fails discards it.")]
	public async ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!_options.Enabled)
		{
			return null;
		}

		DateTimeOffset started = _time.GetUtcNow().ToUniversalTime();
		string id = string.Create(
			CultureInfo.InvariantCulture,
			$"{started:yyyyMMdd'T'HHmmss'Z'}-{RandomNumberGenerator.GetHexString(32, lowercase: true)}");
		SshSessionRecording recording = new(this, context, id, started);

		// The client chooses the command line, so this refuses the session whatever the storage is set to do.
		if (!recording.Fits)
		{
			await AuditAsync(context, id, "fail", SshAuditOutcome.Failure, error: "header too long").ConfigureAwait(false);

			throw new SshRecordingException("The header of the session does not fit in one part of a recording.") { Fault = SshRecordingFault.BadLength };
		}

		_running[id] = true;

		try
		{
			await recording.OpenAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			await recording.DiscardAsync().ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			await AuditAsync(context, id, "fail", SshAuditOutcome.Failure, error: exception.GetType().Name).ConfigureAwait(false);

			return _options.ContinueUnrecorded ? null : throw new SshRecordingException("The recording cannot be written.", exception);
		}

		if (!await AuditAsync(context, id, "start", SshAuditOutcome.Success).ConfigureAwait(false))
		{
			await recording.DiscardAsync().ConfigureAwait(false);

			throw new SshRecordingException("The audit pipeline does not take the start of the recording.") { Fault = SshRecordingFault.NotAudited };
		}

		return recording;
	}

	/// <summary>Adds an event of a recording; returns whether the audit pipeline lets its operation go on.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An audit recorder is a plug-in; one that fails asks for a refusal.")]
	private async ValueTask<bool> AuditAsync(
		SshRecordingContext context,
		string recordingId,
		string action,
		SshAuditOutcome outcome,
		string? error = null,
		IReadOnlyDictionary<string, string>? properties = null)
	{
		if (_audit is null)
		{
			return true;
		}

		SshAuditEvent auditEvent = new()
		{
			Type = SshAuditEventTypes.RECORDING,
			Time = _time.GetUtcNow(),
			Outcome = outcome,
			ConnectionId = context.ConnectionId,
			UserName = context.UserName,
			RemoteEndPoint = context.RemoteEndPoint,
			Action = action,
			Target = recordingId,
			Properties = properties ?? (error is null
				? ReadOnlyDictionary<string, string>.Empty
				: new Dictionary<string, string>(StringComparer.Ordinal) { ["error"] = error }),
		};

		try
		{
			return await _audit.RecordAsync(auditEvent).ConfigureAwait(false);
		}
		catch (Exception)
		{
			return false;
		}
	}
}
