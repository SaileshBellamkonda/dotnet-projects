// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <content>The preparation of a session and its cleanup: what the driver changes in the console output setting of the device, and puts back.</content>
internal sealed partial class FortinetDriver
{
	// The logout is one short line that expects no reply: a second is ample to write it over a working connection, and short enough that a close that has used its time up is not held much longer.
	private static readonly TimeSpan _cutOffLogoutLimit = TimeSpan.FromSeconds(1);

	// Whether the device runs virtual domains. The console settings are then reached inside the global scope.
	private bool _virtualDomains;

	/// <summary>Writes that a best-effort step failed and its failure was ignored; only the type of the exception is written.</summary>
	/// <param name="logger">The logger of the session.</param>
	/// <param name="exception">The failure that was ignored.</param>
	/// <param name="deviceType">The name of the platform.</param>
	/// <remarks>A fault of the logger is swallowed: writing the message must never change what the cleanup does, so the logout that follows is still written.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A fault of the logger must not change what the cleanup does: the logout is still written.")]
	private static void IgnoredFailure(ILogger logger, Exception exception, string deviceType)
	{
		try
		{
			string exceptionType = exception.GetType().Name;
			LogIgnoredFailure(logger, deviceType, exceptionType);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>Writes that a best-effort step failed and its failure was ignored.</summary>
	/// <param name="logger">The logger of the session.</param>
	/// <param name="deviceType">The name of the platform.</param>
	/// <param name="exceptionType">The type name of the exception; the text of the exception is never logged.</param>
	[LoggerMessage(EventId = FortinetLogBlock.IGNORED_FAILURE, EventName = "IgnoredFailure", Level = LogLevel.Debug, Message = "A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.")]
	private static partial void LogIgnoredFailure(ILogger logger, string deviceType, string exceptionType);

	// Whether the console output mode is known to be standard: the device reported it, or this session switched it.
	private bool _standardOutput;

	// Whether this session switched the console output mode from more to standard, so that the close owes the device the restore.
	private bool _restoreOutputMode;

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// <see langword="true"/> only after this session switched the console output mode of the device from <c>more</c> to <c>standard</c>, and <see langword="false"/> on a new driver.
	/// The console output setting is global on the device: the switch also reaches every other administrator who is logged in, from the moment it is applied until the session
	/// restores it when it closes. The restore is best effort, so a device whose restore failed keeps the <c>standard</c> mode.
	/// </para>
	/// </remarks>
	public override bool CleanupRestoresDeviceSettings => _restoreOutputMode;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceReadTimeoutException">No prompt came after the banner or the login, a probe was not answered, or the block that changes the console output mode did not end.</exception>
	/// <exception cref="DeviceUnsupportedException">The release reported by the device is not 6, 7 or 8, or cannot be read. Nothing was changed.</exception>
	/// <exception cref="DeviceModeException">The console output mode is not recognised, or the device did not confirm a change of CLI scope.</exception>
	protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		await AwaitFirstPromptAsync(context, cancellationToken).ConfigureAwait(false);
		_ = await context.RebasePromptAsync(cancellationToken).ConfigureAwait(false);

		// The probes only read, so a release that is refused leaves the device as it was found.
		await ProbeAsync(context, cancellationToken).ConfigureAwait(false);
		_ = await TurnPagingOffAsync(context, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The restore is best effort: a failure there must not prevent the logout.")]
	protected override async ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (_restoreOutputMode)
		{
			try
			{
				await RestoreOutputModeAsync(context, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The close ran out of its time: no step failed, and the logout below is still due.
			}
			catch (Exception ex)
			{
				IgnoredFailure(context.Logger, ex, context.Descriptor.Name);
			}
		}

		// A close that was cut off with the shell unknown types nothing more: what the line would land in cannot be told.
		bool cutOff = cancellationToken.IsCancellationRequested;
		if (cutOff && !context.ShellStateKnown)
		{
			return;
		}

		using CancellationTokenSource? ownLimit = cutOff ? new CancellationTokenSource(_cutOffLogoutLimit, context.TimeProvider) : null;
		await context.WriteLineAsync(FortinetPlatform.LOGOUT_COMMAND, ownLimit?.Token ?? cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Puts the console output mode back to <c>more</c>, when this session switched it to <c>standard</c>.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <exception cref="DeviceModeException">A block could not be left, so nothing was changed; or the device rejected a line of the restore or did not confirm a change of CLI scope.</exception>
	/// <exception cref="DeviceReadTimeoutException">A step was not answered; nothing was written after it.</exception>
	private async ValueTask RestoreOutputModeAsync(DriverContext context, CancellationToken cancellationToken)
	{
		// The lines below typed into an open block would belong to it, and their "end" would apply what it had collected. The prompt is asked for only when a block can be open, so a plain close pays nothing for it.
		if (MayHoldAnOpenBlock(context) || FortinetBlocks.ShowsBlock(context.CurrentPrompt))
		{
			if (!await AbortOpenBlocksAsync(context, cancellationToken).ConfigureAwait(false))
			{
				throw new DeviceModeException(BLOCK_STILL_OPEN_MESSAGE);
			}

			_abortBeforeNextSend = false;
			_sendUnfinished = false;
		}

		if (_virtualDomains)
		{
			await EnterGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}

		await SetOutputModeAsync(context, OUTPUT_MODE_MORE, cancellationToken).ConfigureAwait(false);
		_restoreOutputMode = false;
		_standardOutput = false;

		if (_virtualDomains)
		{
			await LeaveGlobalScopeAsync(context, cancellationToken).ConfigureAwait(false);
		}
	}
}
