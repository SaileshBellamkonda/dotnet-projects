// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;
using GoldBull.NetTiller.Core.Transport;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// An open, prepared session with one device.
/// </summary>
/// <remarks>
/// <para>
/// A session is created over a transport with <see cref="CreateAsync"/>: it logs in, finds the first prompt, and runs the setup steps of the platform. From then on it runs one operation at a time
/// (<see cref="SendCommandAsync"/>, <see cref="SendConfigAsync"/>, <see cref="GetConfigAsync(ConfigSource, CancellationToken)"/>, and the mode and commit operations). A second operation that starts
/// while one is running is refused with an <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <b>Shell state.</b> An operation that ends abnormally (cancelled in the middle of a read, a timeout after a write, the output limit, a closed channel) leaves the shell in a state the engine cannot
/// vouch for: <see cref="IsShellStateKnown"/> becomes <see langword="false"/>, and <see cref="DisposeAsync"/> then skips the graceful logout and closes the transport. A failure that the engine judged from a
/// complete reply (a rejected configuration line, a refused mode change, an unsupported request) leaves the state known. A driver whose cleanup undoes a change that outlives the session
/// (<see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>) is the exception: its cleanup still runs, bounded by <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>.
/// </para>
/// <para>
/// <b>Abort.</b> When the session itself gives up on something (an operation that ends abnormally, a preparation that fails, a close that does not finish in time, an operation that a close found still running
/// after its wait and cancelled) and the transport is an <see cref="IAbortableTransport"/>, the session aborts it, once, so that a call blocked inside the wire library is freed. The abort never throws and does not change what <see cref="DisposeAsync"/> writes to
/// the device. The connection is gone after it, so a further operation on that session fails with a connection error. A failure that a caller reports with <see cref="NoteOperationFailure"/> marks the session
/// but does not abort the transport, and neither does a give-up of a session whose driver restores a setting of the device when it closes (<see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>): that cleanup
/// needs the connection, and the close is bounded and aborts the transport when it is abandoned.
/// </para>
/// <para>
/// <b>Secrets.</b> The password and the enable secret of the connection are held only by the session. They are typed on request of the driver, kept out of every log and exception text, and masked
/// in the output that an exception carries. The private key and its passphrase are kept out of the same texts, but are never typed. The values are those of the connection options, so a value that was decoded from a
/// secret reference is masked exactly like a literal one.
/// </para>
/// <para>
/// <b>Transcript.</b> A session given a <see cref="DeviceConnectionOptions.TranscriptSink"/> (or a <see cref="DeviceConnectionOptions.TranscriptWriter"/> writer) records what it reads from the first byte of the login, what it
/// writes when told to (and what it writes while it closes), the failure of an operation, and the close, with its secrets masked. A transcript that cannot be kept fails the session.
/// </para>
/// <para>
/// <b>Write gate.</b> A session given a <see cref="DeviceConnectionOptions.WriteGate"/> asks it before it writes the text of a caller: a command, a configuration line (the whole list of a send before its first line, then each
/// line again), the configuration-mode command the caller chose, raw text, a commit and a save; see <see cref="ISessionWriteGate"/> for what is asked and what is not. A gate that denies, throws or answers nothing refuses the write
/// with a <see cref="DeviceUnsupportedException"/> of fixed text, before anything is written and before the clock of the operation starts; the refusal leaves the shell state known. A session built by hand enforces nothing unless
/// its options carry a gate.
/// </para>
/// <para>
/// <b>Closing.</b> <see cref="DisposeAsync"/> never throws and always returns: the transport is closed within <see cref="DeviceConnectionOptions.SessionCloseTimeout"/> and abandoned after that
/// (and aborted, when it can be).
/// </para>
/// <para>
/// <b>Closing while an operation runs.</b> A close that starts while an operation runs refuses every new operation at once (with the <see cref="ObjectDisposedException"/> of a closed session) and lets the
/// running one finish, for up to half of <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>. When it finishes in time, the session closes exactly as an idle one does, after the operation. When it does not,
/// the session cancels it itself (the token of the caller is not touched), marks the shell as not known, and gives it a tenth of the timeout to let go of the connection. A driver whose cleanup restores a setting
/// of the device (<see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>) then drops what the interrupted operation left unread, finds the prompt again, and runs its cleanup with the rest of the timeout;
/// any other driver gets its transport aborted instead. An operation that still does not let go has the transport aborted and one warning logged that settings of the device may not have been restored.
/// The cleanup never reads or writes while an operation still uses the connection, and the phases together never take longer than one <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>, apart from the
/// separately bounded close of the transport itself.
/// </para>
/// </remarks>
public sealed partial class DeviceSession : IAsyncDisposable
{
	/// <summary>The message for connection options that carry no driver registry.</summary>
	internal const string NO_DRIVER_REGISTRY = "The connection options carry no driver registry, so the device type cannot be resolved. Set DriverRegistry to the registry that the driver configuration of the host builds.";

	private readonly IDeviceTransport _transport;

	private readonly DeviceConnectionOptions _options;

	private readonly DeviceDriver _driver;

	private readonly TransportDescriptor _protocol;

	private readonly TransportLoginStyle _login;

	private readonly SessionContext _context;

	private readonly SessionStateMachine _state = new();

	private readonly BoundedCloser _closer;

	// Cancelled by a close that finds an operation still running after its wait; every operation links its token to it.
	private readonly CancellationTokenSource _closing = new();

	private readonly ILogger _logger;

	private readonly SecretSet _secrets;

	private readonly ReplyInterruptions _interruptions;

	private SessionTranscriptRecorder? _recorder;

	private Exception? _shellSafeFailure;

	private int _aborted;

	// The cancellation of _closing while a close runs, so that the dispose does not race callbacks that are still running.
	private Task? _cancelling;

	private DeviceSession(IDeviceTransport transport, DeviceConnectionOptions options, DeviceDriver driver, TransportDescriptor protocol)
	{
		_transport = transport;
		_options = options;
		_driver = driver;
		_protocol = protocol;
		_login = protocol.Login;
		_logger = options.Logger ?? NullLogger.Instance;
		_closer = new BoundedCloser(options);
		DeviceType = options.DeviceType.Trim();

		PatternCache patterns = new();
		// The key material is scrubbed too, but never typed. The options hold the values as the connection uses them, so a value decoded from a secret reference is in the set exactly like a literal one.
		_secrets = new SecretSet(options.Password, options.PrivilegedModeSecret, [options.PrivateKey, options.PrivateKeyPassphrase], options.OutputNewLine);
		_context = new SessionContext(transport, options, driver.Platform, _secrets, patterns, _state);
		_interruptions = new ReplyInterruptions(driver.Platform.Prompt);
	}

	/// <summary>Sets the redaction of the device text that the session hands to its caller from now on.</summary>
	/// <param name="redaction">The redaction.</param>
	/// <remarks>The client calls it on every session it opens when its credential domain redacts command output, whatever session factory made the session.</remarks>
	internal void RedactOutputWith(ConfigRedaction redaction) => _context.OutputRedaction = redaction;

	/// <summary>Gets the number of configuration lines written to the device by the last <see cref="SendConfigAsync"/> call.</summary>
	/// <value>The count of lines written since the call started; zero before any call. A driver's own preparation lines are not counted. A call that is refused because another operation runs leaves the count of the running send alone.</value>
	public int ConfigLinesSent { get; private set; }

	/// <summary>Gets whether the engine can vouch for the state of the shell.</summary>
	/// <value>
	/// <see langword="false"/> once an operation ended abnormally (or <see cref="NoteOperationFailure"/> was called for one); it never becomes <see langword="true"/> again.
	/// A session whose state is not known skips the graceful logout when it closes and must not be reused.
	/// </value>
	public bool IsShellStateKnown => !_state.IsPoisoned;

	/// <summary>Gets the prompt without its terminator, as the last preparation or mode change found it.</summary>
	/// <value>The base prompt; empty for a platform that has no prompt to find.</value>
	internal string BasePrompt => _context.Prompt.Base;

	/// <summary>Gets what the transport learned about the device while it connected.</summary>
	/// <value>The details, or <see langword="null"/> when the transport has none to tell (it does not implement <see cref="IDeviceConnectionDetailsSource"/>).</value>
	internal DeviceConnectionDetails? ConnectionDetails => (_transport as IDeviceConnectionDetailsSource)?.ConnectionDetails;

	/// <summary>Gets whether the platform has a privileged (enable) mode that a secret opens.</summary>
	/// <value><see langword="true"/> when the driver of the platform supports the enable mode.</value>
	internal bool SupportsEnableMode => _driver.SupportsEnableMode;

	/// <summary>Gets or sets whether terminal escape sequences are removed from what the device prints.</summary>
	/// <value>The setting of the platform until it is changed.</value>
	internal bool StripEscapeSequences
	{
		get => _context.Engine.RemoveEscapeSequences;
		set => _context.Engine.RemoveEscapeSequences = value;
	}

	/// <summary>Gets the device type the session was opened with.</summary>
	/// <value>The device type key, trimmed.</value>
	internal string DeviceType { get; }

	/// <summary>Gets the context of the session: the writes, the reads and the secrets that a driver hook can use.</summary>
	/// <value>The context; tests build the raw primitives of the channel over it.</value>
	internal SessionContext Context => _context;

	/// <summary>Gets the options the session was opened with.</summary>
	/// <value>The connection options; tests build the raw primitives of the channel over them.</value>
	internal DeviceConnectionOptions Options => _options;

	/// <summary>Gets the driver the registry chose for the device type.</summary>
	/// <value>The driver of the session; tests use it to tell which platform a device type resolved to.</value>
	internal DeviceDriver Driver => _driver;

	/// <summary>Gets the identifier of the transcript of the session.</summary>
	/// <value>The identifier that names the transcript files of the session (the one of <see cref="DeviceConnectionOptions.SessionId"/> when it was set), or <see langword="null"/> when the session keeps no transcript.</value>
	internal Guid? TranscriptSessionId => _recorder?.SessionId;

	/// <summary>Gets whether the session is open and the channel is alive.</summary>
	/// <value><see langword="true"/> until the session closes or the device closes the channel.</value>
	internal bool IsAlive => !_state.IsClosingOrClosed && _transport.IsAlive;

	/// <summary>Opens a session over a transport that is already connected and authenticated.</summary>
	/// <param name="transport">The transport. The session owns it from now on: it is closed when the session closes, and also when this method fails.</param>
	/// <param name="options">The connection options; they select the driver, hold the credentials, and set the timeouts and limits.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the prepared session.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="transport"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The options set both <see cref="DeviceConnectionOptions.TranscriptWriter"/> and
	/// <see cref="DeviceConnectionOptions.TranscriptSink"/>, or either one for a session that redacts its output
	/// (<see cref="NetTillerOptions.RedactCommandOutput"/>); the transport is closed.</exception>
	/// <exception cref="DeviceUnsupportedException">The options carry no driver registry, the device type has no driver,
	/// the options carry no descriptor of the session protocol, or the platform of the device type does not accept the
	/// login style of the protocol; the message is fixed for the registry, the descriptor and the login style.</exception>
	/// <exception cref="DevicePromptNotFoundException">No prompt of the platform was found.</exception>
	/// <exception cref="DeviceReadTimeoutException">The device did not answer within the read timeout while the session was prepared.</exception>
	/// <exception cref="DeviceAuthenticationException">A session whose transport authenticates while it connects is asked for a new password before its first prompt, because the password of the account has expired. The message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// This is the entry point for a transport the library does not create itself (a test double, a console server, a recorded session). A client that opens the connection too calls it after the
	/// transport authenticated. The session is closed without a graceful logout when it cannot be prepared.
	/// </para>
	/// <para>
	/// A server that accepts an expired password may run the program that changes it in place of the shell. When the output before the first prompt ends in the question of that program (the old password, the new password),
	/// the open fails at once with a <see cref="DeviceAuthenticationException"/> and nothing is typed in answer: the only write is the Enter key that every open starts with. Text that merely mentions a password change and
	/// is followed by the prompt is ignored, and so is the same text after the first prompt.
	/// </para>
	/// <para>
	/// <b>The session protocol.</b> How the session logs in is decided by <see cref="DeviceConnectionOptions.Transport"/>, the descriptor of the session protocol (<see cref="TransportDescriptor.Login"/>), and by nothing else: a
	/// protocol whose login is a dialog in the session (<see cref="TransportLoginStyle.InBandDialog"/>) must be passed in the options, or the dialog is not run. The descriptor is required: options without one are refused,
	/// the transport is closed, and so are options whose descriptor has a login style that the platform of the device type does not accept (<see cref="PlatformDescriptor.AcceptedLogins"/>). A client always stamps the descriptor of its credential domain on the options it builds.
	/// </para>
	/// <para>
	/// <b>The driver registry.</b> The driver of the session is the one that <see cref="DeviceConnectionOptions.DriverRegistry"/> holds for the device type, and the registry is required: the session has no registry of its own to fall back to, so options without one are refused,
	/// and the transport is closed. A client always stamps the driver registry of its container on the options it builds.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public static async Task<DeviceSession> CreateAsync(IDeviceTransport transport, DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(options);

		ILogger logger = options.Logger ?? NullLogger.Instance;
		DeviceDriver driver;
		TransportDescriptor protocol;
		try
		{
			driver = RequireRegistry(options).Resolve(options.DeviceType);
			protocol = ProtocolSupport.Require(driver.Platform, options.Transport);
		}
		catch (DeviceUnsupportedException)
		{
			await CloseUnusedTransportAsync(transport, options, logger).ConfigureAwait(false);
			throw;
		}

		if (options.TranscriptWriter is not null && options.TranscriptSink is not null)
		{
			await CloseUnusedTransportAsync(transport, options, logger).ConfigureAwait(false);
			throw new ArgumentException("Set either TranscriptWriter or TranscriptSink, not both.", nameof(options));
		}

		// A recording receives the device text as the device printed it: a session that redacts its output has none.
		if (options.OutputRedaction is not null && (options.TranscriptWriter is not null || options.TranscriptSink is not null))
		{
			await CloseUnusedTransportAsync(transport, options, logger).ConfigureAwait(false);
			throw new ArgumentException(NetTillerOptionsValidator.RECORDING_WITH_REDACTION_MESSAGE, nameof(options));
		}

		DeviceSession session = new(transport, options, driver, protocol);
		try
		{
			// The transcript is open before the first byte of the login is exchanged, so the greeting and the prompts of the login are part of it.
			session._recorder = await SessionTranscriptRecorder.OpenAsync(options, session._secrets, cancellationToken).ConfigureAwait(false);
			session._context.Transcript = session._recorder;
			try
			{
				await session.OpenAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (RegexMatchTimeoutException timeout)
			{
				// Nothing of a caller was sent yet, so the failure is retriable.
				throw session._context.Engine.PatternTimeout(timeout);
			}
		}
		catch (Exception ex)
		{
			// A login or preparation that failed half way leaves the shell in an unknown state: abort, then close without a graceful logout.
			if (session._recorder is not null)
			{
				await session._recorder.ErrorAsync(ex).ConfigureAwait(false);
			}

			session.GiveUp(ex);
			await session.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return session;
	}

	/// <summary>Requires that connection options carry a driver registry.</summary>
	/// <param name="options">The connection options.</param>
	/// <returns>The driver registry of <paramref name="options"/>, which is not <see langword="null"/>.</returns>
	/// <exception cref="DeviceUnsupportedException"><paramref name="options"/> carries no driver registry; the message is fixed (<see cref="NO_DRIVER_REGISTRY"/>).</exception>
	internal static DeviceDriverRegistry RequireRegistry(DeviceConnectionOptions options) =>
		options.DriverRegistry ?? throw new DeviceUnsupportedException(NO_DRIVER_REGISTRY);

	/// <summary>Records that an operation on this session failed or was interrupted, so the session closes without the graceful logout.</summary>
	/// <param name="exception">The failure.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Callers that wrap a session call it for every failure they see; it can be repeated. A failure that the engine itself judged from a complete reply does not change the state.
	/// The call only marks the session: it does not abort the transport, so a caller can still run a cleanup on the session after it reported a failure.
	/// </remarks>
	public void NoteOperationFailure(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (ReferenceEquals(Volatile.Read(ref _shellSafeFailure), exception))
		{
			return;
		}

		if (_state.Poison())
		{
			NetTillerLog.SessionPoisoned(_logger, DeviceType, exception.GetType().Name);
		}
	}

	/// <summary>Records a failure the session cannot vouch for the shell after, and aborts the transport: the session gives up on the operation it was running.</summary>
	/// <param name="exception">The failure.</param>
	/// <remarks>
	/// A failure that the engine itself judged from a complete reply changes nothing and aborts nothing. The abort does not depend on whether this call is the one that poisoned the session: a session that
	/// a caller marked earlier still aborts when its own operation fails later. A driver that restores a setting of the device in its cleanup (<see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>) keeps the
	/// connection: the session is poisoned, and the abort is left to the bounded close.
	/// </remarks>
	private void GiveUp(Exception exception)
	{
		if (ReferenceEquals(Volatile.Read(ref _shellSafeFailure), exception))
		{
			return;
		}

		NoteOperationFailure(exception);

		// The cleanup of a driver that restores a setting of the device runs on this connection when the session closes; the bounded close aborts it if it hangs.
		if (!_driver.CleanupRestoresDeviceSettings)
		{
			AbortTransport();
		}
	}

	/// <summary>Aborts the transport of this session, at most once.</summary>
	private void AbortTransport()
	{
		if (Interlocked.Exchange(ref _aborted, 1) == 0)
		{
			TryAbort(_transport, _logger, DeviceType);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An abort must never throw: a transport that fails to abort is logged and ignored, and the failure that made the session give up stays the one the caller sees.")]
	private static void TryAbort(IDeviceTransport transport, ILogger logger, string deviceType)
	{
		if (transport is not IAbortableTransport abortable)
		{
			return;
		}

		try
		{
			abortable.Abort();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			NetTillerLog.IgnoredFailure(logger, ex, deviceType);
		}
	}

	/// <summary>Closes the session: logs out when the state of the shell is known, then closes the transport within its bound.</summary>
	/// <returns>A task that completes when the session is closed. It never throws.</returns>
	/// <remarks>
	/// <para>A second call returns at once.</para>
	/// <para>
	/// A close that finds an operation running refuses new operations at once, waits for the running one for up to half of <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>, and then cancels it and gives it a
	/// tenth of the timeout to let go of the connection. The cleanup of the driver starts only after the operation let go, so the two never use the connection at the same time, and it gets what is left of one timeout.
	/// An operation that never lets go has the transport aborted and a warning logged. See <see cref="DeviceSession"/> for the whole sequence.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: cleanup and close failures are logged and ignored.")]
	public async ValueTask DisposeAsync()
	{
		if (!_state.TryBeginClose(out bool wasBusy))
		{
			return;
		}

		// One timeout bounds the wait for a running operation, the grace after cancelling it, and the cleanup together.
		long started = _context.TimeProvider.GetTimestamp();
		OperationHandover handover = wasBusy ? await DrainOperationAsync().ConfigureAwait(false) : OperationHandover.Quiet;

		// What the session writes from here on is the end of the record: the mode exits and the logout are recorded even when writes are not.
		_recorder?.BeginFinal();
		try
		{
			if (handover is OperationHandover.Stuck)
			{
				// The operation still uses the connection, so the session neither reads nor writes: cutting the connection also frees a call the operation is blocked in.
				NetTillerLog.OperationIgnoredClose(_logger, TranscriptSessionId ?? _options.SessionId ?? Guid.Empty, DeviceType);
				AbortTransport();
			}
			else if (_transport.IsAlive)
			{
				if (_state.IsPoisoned && !_driver.CleanupRestoresDeviceSettings)
				{
					NetTillerLog.CleanupSkipped(_logger, DeviceType);
					if (handover is OperationHandover.Interrupted)
					{
						// An operation that swallowed its cancellation did not give up by itself.
						AbortTransport();
					}
				}
				else
				{
					// Bounded like the close of the transport, so that a device that stops answering cannot hold the caller (and its device slot) for the length of a read timeout.
					TimeSpan remaining = _closer.Limit - _context.TimeProvider.GetElapsedTime(started);
					using CancellationTokenSource limit = new(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, _context.TimeProvider);
					_context.DefaultSettle = _driver.Platform.Timing.ModeCheckSettle;
					if (handover is OperationHandover.Interrupted)
					{
						await FindPromptAfterInterruptionAsync(limit.Token).ConfigureAwait(false);
					}

					await _driver.CleanupAsync(_context, limit.Token).ConfigureAwait(false);
				}
			}
		}
		catch (Exception ex)
		{
			NetTillerLog.CleanupFailed(_logger, ex, DeviceType);
		}

		// Never throws and is bounded: a close that blocks in the carrier is abandoned after SessionCloseTimeout, so the caller (and the device slot it holds) is released.
		// The blocked close keeps its thread, so the abort frees what it never reached.
		if (!await CloseTransportAsync(_transport, _closer, _logger, DeviceType).ConfigureAwait(false))
		{
			AbortTransport();
		}

		// The sent lines that the session remembered hold secrets, and nothing is read from this connection any more.
		_context.ForgetSentLines();

		// Closing the transcript is bounded like closing the transport, so that a store that hangs cannot keep the caller (and its device slot).
		if (_recorder is { } recorder)
		{
			_ = await _closer.RunAsync(() => recorder.DisposeAsync().AsTask()).ConfigureAwait(false);
		}

		// An operation that never let go has linked to the token already; one that is about to start is refused by the state. A callback of the cancellation that still runs (it blocks) keeps the source undisposed.
		if (_cancelling is null or { IsCompleted: true })
		{
			_closing.Dispose();
		}

		_state.Close();
	}

	/// <summary>Closes a transport that no session took over (the device type has no driver, or the session cannot be built), and aborts it when the close is abandoned.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="options">The connection options, which hold the close limit.</param>
	/// <param name="logger">The logger.</param>
	private static async ValueTask CloseUnusedTransportAsync(IDeviceTransport transport, DeviceConnectionOptions options, ILogger logger)
	{
		// Bounded like every other close: this path holds the device slot too.
		if (!await CloseTransportAsync(transport, new BoundedCloser(options), logger, options.DeviceType).ConfigureAwait(false))
		{
			TryAbort(transport, logger, options.DeviceType);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a failing transport close is logged and ignored.")]
	private static async ValueTask<bool> CloseTransportAsync(IDeviceTransport transport, BoundedCloser closer, ILogger logger, string deviceType) =>
		await closer.RunAsync(async () =>
		{
			try
			{
				await transport.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				NetTillerLog.TransportCloseFailed(logger, ex, deviceType);
			}
		}).ConfigureAwait(false);

	private async Task OpenAsync(CancellationToken cancellationToken)
	{
		_state.Authenticate();
		_context.DefaultSettle = _driver.Platform.Timing.SetupSettle;

		// A shell that waits for a new password shows no prompt: the reads before the first prompt end at once, as an authentication failure, when the device ends its output with that question. A login that is a dialog in
		// the session has one of its own, so only a session whose transport authenticates scans, and a style that is no style is refused by the rule that decides it. The scan is over when the open is, whether or not it reached a prompt.
		_context.ScansForExpiredPassword = !RunsLoginDialog(_login);
		try
		{
			await LoginAsync(cancellationToken).ConfigureAwait(false);

			_state.Prepare();
			await _context.WriteRawAsync(_context.EnterSequence, WriteOrigin.Engine, cancellationToken).ConfigureAwait(false);
			await _driver.PrepareAsync(_context, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_context.ScansForExpiredPassword = false;
		}

		_context.StartMode = _context.Mode;

		// A driver may send configuration lines while it prepares the session: they are not the caller's.
		ConfigLinesSent = 0;
		_linesStaged = false;
		_context.DefaultSettle = _driver.Platform.Timing.CommandSettle;
		_state.Ready();
		NetTillerLog.SessionPrepared(_logger, DeviceType, _driver.GetType().Name);
	}

	/// <summary>Runs the login hook that the login style of the session protocol asks for: the login dialog of the driver for a protocol that logs in with a dialog in the session, the post-authentication hook for any other, never both.</summary>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the login is done.</returns>
	/// <exception cref="DeviceAuthenticationException">The login dialog failed, or did not finish within <see cref="DeviceConnectionOptions.ConnectionTimeout"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The login style is neither of the two styles, which the check of the protocol of the options already refuses; the message is fixed (<see cref="ProtocolSupport.NOT_SUPPORTED"/>).</exception>
	private async Task LoginAsync(CancellationToken cancellationToken)
	{
		if (RunsLoginDialog(_login))
		{
			await LoginDialogAsync(cancellationToken).ConfigureAwait(false);
			return;
		}

		await _driver.LoginAsync(_context, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Says whether a session whose protocol has a login style runs the login dialog of the driver: the one rule that the login and the scan for an expired password both follow.</summary>
	/// <param name="login">The login style of the session protocol.</param>
	/// <returns><see langword="true"/> for <see cref="TransportLoginStyle.InBandDialog"/>, <see langword="false"/> for <see cref="TransportLoginStyle.TransportAuthenticated"/>.</returns>
	/// <exception cref="DeviceUnsupportedException"><paramref name="login"/> is neither of the two styles, the unset one or a value outside the enumeration, which the check of the protocol of the options already refuses; the message is fixed (<see cref="ProtocolSupport.NOT_SUPPORTED"/>).</exception>
	/// <remarks>A style that is no style is refused and never taken for a transport that authenticates, so neither reader of the rule falls through to the path of the transport.</remarks>
	internal static bool RunsLoginDialog(TransportLoginStyle login) => login switch
	{
		TransportLoginStyle.TransportAuthenticated => false,
		TransportLoginStyle.InBandDialog => true,
		_ => throw new DeviceUnsupportedException(ProtocolSupport.NOT_SUPPORTED),
	};

	/// <summary>Runs the login dialog of the driver, which a protocol that logs in with a dialog in the session asks for.</summary>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the login is done.</returns>
	/// <exception cref="DeviceAuthenticationException">The login dialog failed, or did not finish within <see cref="DeviceConnectionOptions.ConnectionTimeout"/>.</exception>
	private async Task LoginDialogAsync(CancellationToken cancellationToken)
	{
		// A login dialog ends only at the first prompt, so the connection timeout bounds the whole exchange. Its expiry is a failed login; a cancellation by the caller stays one.
		using CancellationTokenSource bound = new(_options.ConnectionTimeout, _context.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, bound.Token);
		try
		{
			await _driver.DialogLoginAsync(_context, linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new DeviceAuthenticationException("The login did not complete within the connection timeout.");
		}
	}

	/// <summary>Runs one operation: one at a time, with the settle time of its kind, and with the shell state judged from how it ends.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="settle">The settle time reads of this operation use unless a read names its own.</param>
	/// <param name="operation">The operation.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The result of the operation.</returns>
	private async Task<T> RunAsync<T>(TimeSpan settle, Func<CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken)
	{
		_state.Begin();
		int limit = _context.Limit;
		try
		{
			// A close that finds this operation still running after its wait cancels it through the token of the session, so the operation observes that cancellation besides the one of the caller.
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
			_context.DefaultSettle = settle;
			_context.ForgetWrites();

			// What is known of rewritten lines is about the text that is handed out; text that an earlier read left buffered is handed out by this one, so it is kept until nothing but white space is left.
			if (!_context.Engine.RetainsText)
			{
				_context.Engine.RawLines?.Forget();
			}
			try
			{
				return await operation(linked.Token).ConfigureAwait(false);
			}
			catch (RegexMatchTimeoutException timeout)
			{
				// Device text and commands are matched at many places of an operation, not only by the read engine; a timeout at any of them is the same read failure.
				throw _context.Engine.PatternTimeout(timeout);
			}
		}
		catch (Exception ex)
		{
			// Once something that changes the device was sent, the device may have acted on it: no failure of the operation says it can be repeated, or that the device is untouched.
			if (_context.ChangeSent && ex is NetTillerException failure)
			{
				failure.MarkAfterChange();
			}

			// An operation that failed did not end where it meant to: the close asks the device where the session is.
			_context.ForgetPrompt();

			// Judged from the type unless the operation said otherwise: an exception that comes from reading a complete reply (a mode the device refused, a rejected line, an unsupported
			// request) leaves the shell at a prompt, while one that comes from the channel (cancelled, timed out, closed, over the limit) does not: the session gives up on it and aborts the transport.
			if (IsShellSafe(ex))
			{
				// Registered, so that a caller that reports every failure it sees with NoteOperationFailure does not poison the session with this one.
				_ = ShellSafe(ex);
			}
			else
			{
				// A failure that comes from the channel can leave the rest of a reply unread. One that the operation marked as leaving the shell at its prompt did not.
				if (!ReferenceEquals(Volatile.Read(ref _shellSafeFailure), ex))
				{
					_context.LeaveReplyOpen();
				}

				GiveUp(ex);
			}

			if (_recorder is not null)
			{
				await _recorder.ErrorAsync(ex).ConfigureAwait(false);
			}

			throw;
		}
		finally
		{
			// What changes the device was sent to it: a later refusal in the same operation of the session does not say that the device is untouched.
			if (_context.ChangeSent)
			{
				Volatile.Write(ref _changesSent, 1);
			}

			_context.Limit = limit;
			_context.DefaultSettle = _driver.Platform.Timing.CommandSettle;
			_state.End();
		}
	}

	/// <summary>Runs a check that happens before anything is written, and registers its failure as one that leaves the shell where it was.</summary>
	/// <param name="check">The check.</param>
	private void ValidateBeforeSending(Action check)
	{
		try
		{
			check();
		}
		catch (Exception ex) when (ex is ArgumentException or DeviceUnsupportedException or DeviceConfigException)
		{
			_ = ShellSafe(ex);
			throw;
		}
	}

	private static bool IsShellSafe(Exception exception) =>
		exception is ArgumentException or DeviceModeException or DeviceUnsupportedException or DeviceAuthenticationException;

	/// <summary>Marks a failure as one that leaves the shell at a known prompt.</summary>
	/// <typeparam name="TException">The type of the exception.</typeparam>
	/// <param name="exception">The failure.</param>
	/// <returns>The same exception, to throw.</returns>
	private TException ShellSafe<TException>(TException exception)
		where TException : Exception
	{
		Volatile.Write(ref _shellSafeFailure, exception);
		return exception;
	}

	/// <summary>Refuses a call on a session that is closing or closed.</summary>
	/// <exception cref="ObjectDisposedException">The session is closing or closed.</exception>
	internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_state.IsClosingOrClosed, this);
}
