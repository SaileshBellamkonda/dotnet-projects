// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Fortinet FortiOS driver: a firewall without enable or configuration modes, whose configuration lines are collected in blocks that apply when they end.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Fortinet platform description): the prompt, and the absence of modes, commit, and save. The class adds what data cannot say.
/// </para>
/// <para>
/// <b>Preparation.</b> The session waits for a prompt or for the post-login banner (a text that ends with the line <c>(Press 'a' to accept):</c>, answered with <c>a</c> and a carriage return), finds the base prompt, and asks whether virtual domains are
/// enabled (<c>get system status | grep Virtual</c>), which release of FortiOS runs (<c>get system status | grep Version</c>: 6, 7 and 8 open; any other release is refused before anything is
/// changed), and which console output mode is configured (<c>show full-configuration system console</c>). Unless the mode is <c>standard</c> already, it then switches it to
/// <c>standard</c> (no paging) with <c>config system console</c>, <c>set output standard</c>, and <c>end</c>. With virtual domains the console settings are read and changed inside <c>config global</c>, which is left
/// with <c>end</c>. Disabling paging needs a role that may change the console output settings: a line of the change that the device rejects, or a change of scope that it does not confirm, fails the preparation with a
/// <see cref="DeviceModeException"/>. The mode is not read back.
/// </para>
/// <para>
/// <b>Global commands.</b> With virtual domains, <c>get system interface physical</c> and <c>diagnose hardware deviceinfo nic</c> are accepted only inside <c>config global</c>. The driver types each of them there
/// and leaves the scope with <c>end</c>, also after a failure that left the shell at its prompt. A scope line that is not answered leaves the state of the shell unknown.
/// </para>
/// <para>
/// <b>Open blocks.</b> FortiOS keeps what a <c>config</c> or <c>edit</c> block has collected until the block ends: <c>end</c> (or <c>next</c>) applies it, <c>abort</c> discards it, and the prompt shows the open
/// block. Because the platform has no configuration mode to leave, a rejected line would leave the session inside its block, and the next commands (the cleanup that restores the console output mode, or the
/// inverse lines of a rollback) would be typed into that block, where <c>end</c> then applies the half-entered edit. So the driver sends <c>abort</c> until the prompt shows no block, after a rejected line (when the
/// send is to leave its mode), before the cleanup restores the output mode of a session that may have left a block open, and before the next send after a failure that left a block open (a rejected line when the
/// send was to stay where it is, or a failure in the middle of a send). The block that held the rejected line is therefore not applied; blocks that already ended stay applied. A block that the prompt still shows
/// after four aborts (or a prompt that cannot be read) leaves the state of the shell unknown, and a later send with lines is refused with a <see cref="DeviceModeException"/> until the block can be left, so no line is
/// typed into it.
/// </para>
/// <para>
/// <b>What the device still holds.</b> The abort discards the lines of the block, so the lines accepted before the rejected one are not all on the device. <see cref="DeviceConfigException.RetainedLineCount"/> is the
/// number of lines that came before the outermost <c>config</c> or <c>edit</c> block that was still open at the rejected line (all of them when no block was open); see <see cref="FortinetBlocks"/>. The count is
/// <see langword="null"/> (not known) when the abort did not leave the block, when the send began inside a block that an earlier send had left open, and when a line of the send is itself an <c>abort</c>,
/// <c>exit</c> or <c>quit</c> or a shortened form of a block command. The model is checked against the scripted device only.
/// </para>
/// <para>
/// <b>Cleanup.</b> The console output mode belongs to the device and outlives the session, so a session that switched it from <c>more</c> to <c>standard</c> restores it when it closes, also when the state of the shell is
/// not known (<see cref="CleanupRestoresDeviceSettings"/>), and then logs out with <c>exit</c>. The restore is best effort: a failure there never prevents the logout, and nothing is typed into a block that
/// could not be left. When the state of the shell is known, the end of the time the close has does not prevent it either (the logout is written within a short time of its own); when it is not known, nothing
/// more is typed once that time is up.
/// </para>
/// <para>Serves <c>fortinet</c>, over SSH only. Only the running configuration exists on FortiOS (it is persistent; there is no startup configuration).</para>
/// </remarks>
internal sealed partial class FortinetDriver : DeviceDriver
{
	private const int MAX_ABORT_ATTEMPTS = 4;

	private const string ABORT_COMMAND = "abort";

	// A keyword ends at a boundary, so "Command failover" is not "Command fail".
	private const string ERROR_PATTERN = @"^[ \t]*(?:command[ \t]+parse[ \t]+error|Command[ \t]+fail|Unknown[ \t]+action)(?![\w-])";

	private const string BLOCK_STILL_OPEN_MESSAGE = "The session is still inside a configuration block that could not be left with 'abort', so the state of the shell is unknown.";

	private const string LINES_NOT_SENT_MESSAGE = "The configuration lines were not sent: an earlier send left a configuration block open, and it could not be left with 'abort', so the lines would have been typed into it. No configuration line was written. The state of the shell is unknown.";

	// True after a rejected line left its block open (the send was to stay where it is) or the block could not be left: the next send looks at the prompt and aborts first.
	private bool _abortBeforeNextSend;

	// True from the moment a configuration send begins until it ends or its block is left: while it is, and the state of the shell is not known, the prompt the session last read may no longer be where the shell is.
	private bool _sendUnfinished;

	/// <summary>Initializes a new instance of the <see cref="FortinetDriver"/> class.</summary>
	public FortinetDriver()
		: base(FortinetPlatform.Descriptor)
	{
	}

	/// <inheritdoc/>
	/// <remarks>"command parse error before '...'", "Command fail. Return code ...", or "Unknown action ...", at the start of a line.</remarks>
	public override string DefaultErrorPattern => ERROR_PATTERN;

	/// <inheritdoc/>
	/// <remarks>
	/// The platform has no configuration mode to enter. What a send needs is to start from a place where its lines are not typed into a block that a failure left open: when a rejected line left its block open, or an
	/// earlier send never ended and the state of the shell is not known, the driver looks at the prompt and sends <c>abort</c> until it shows no block. A block that is open because an earlier, successful send left it so is
	/// the caller's own and is not touched.
	/// </remarks>
	/// <exception cref="DeviceModeException">An earlier failure left a configuration block open and it could not be left with <c>abort</c>. Nothing was written to the device but the aborts.</exception>
	protected override async ValueTask<string> EnterConfigAsync(DriverContext context, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (MayHoldAnOpenBlock(context))
		{
			// Neither the mark nor the unknown state of the shell goes away before the block is left, so a send that is refused here, or whose abort is cut off, is looked at again by the next one.
			if (!await AbortOpenBlocksAsync(context, cancellationToken).ConfigureAwait(false))
			{
				throw new DeviceModeException(LINES_NOT_SENT_MESSAGE);
			}

			_abortBeforeNextSend = false;
		}

		_sendUnfinished = true;
		return string.Empty;
	}

	/// <inheritdoc/>
	/// <remarks>The platform has no configuration mode to leave. The session calls the hook when a send ended without a failure, and that is all it is used for here: the prompt the send read last is where the shell is.</remarks>
	protected override async ValueTask<string> ExitConfigAsync(DriverContext context, CancellationToken cancellationToken)
	{
		string output = await base.ExitConfigAsync(context, cancellationToken).ConfigureAwait(false);
		_sendUnfinished = false;
		return output;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Sends <c>abort</c> until the prompt shows no block: a rejected line left the session inside the block that held it, and what the block collected would otherwise be applied by the <c>end</c> of whatever
	/// is typed next. An abort that fails or is cancelled ends the hook with an exception, which leaves the state of the shell unknown, and the next send looks at the prompt for that reason.
	/// </remarks>
	protected override async ValueTask<string> LeaveConfigAfterFailureAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (!await AbortOpenBlocksAsync(context, cancellationToken).ConfigureAwait(false))
		{
			throw new DeviceModeException(BLOCK_STILL_OPEN_MESSAGE);
		}

		_abortBeforeNextSend = false;
		_sendUnfinished = false;
		return string.Empty;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The lines of the send before the outermost block that was open at the rejected line (see <see cref="FortinetBlocks"/>). The count is not known when the abort did not leave the block, and when the send began
	/// inside a block that an earlier send had left open (the prompt the first line was typed at shows it).
	/// </para>
	/// <para>
	/// When the engine did not clean up (the send was to stay where it is) the block that held the line stays open, and the next send starts by aborting it. This method is the only notice the driver gets of that,
	/// so it keeps the flag.
	/// </para>
	/// </remarks>
	protected override int? RetainedLineCountAfterRejection(RejectedSend rejected)
	{
		ArgumentNullException.ThrowIfNull(rejected);

		if (rejected.Cleanup != RejectionCleanup.Left)
		{
			_abortBeforeNextSend = true;
		}

		if (rejected.Cleanup == RejectionCleanup.Failed || rejected.StartPrompt.Length == 0 || FortinetBlocks.ShowsBlock(rejected.StartPrompt))
		{
			return null;
		}

		return FortinetBlocks.LinesBeforeOutermostOpenBlock(rejected.Commands, rejected.Index);
	}

	/// <summary>Sends a command and reads its reply up to the next prompt, which also covers the changing prompt of <c>config global</c>.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="line">The command.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The reply, without the echo of the command and ending with the prompt.</returns>
	private static async ValueTask<string> SendAsync(DriverContext context, string line, CancellationToken cancellationToken)
	{
		await context.WriteLineAsync(line, cancellationToken).ConfigureAwait(false);

		// The echo comes first, so a prompt the device drew before it answered cannot end the read of the reply.
		if (context.VerifiesEcho)
		{
			RequireComplete(context, await context.ReadUntilAsync(EchoOf(line), cancellationToken).ConfigureAwait(false));
		}

		DriverReadResult reply = await context.ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken).ConfigureAwait(false);
		RequireComplete(context, reply);
		return reply.Text;
	}

	/// <summary>Determines whether the shell may be inside a block that the prompt last read does not show.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <returns><see langword="true"/> when a rejected line left its block open, or a configuration send never ended and the state of the shell is not known.</returns>
	private bool MayHoldAnOpenBlock(DriverContext context) => _abortBeforeNextSend || (_sendUnfinished && !context.ShellStateKnown);

	/// <summary>Leaves every open <c>config</c> or <c>edit</c> block with <c>abort</c>, which discards what the block collected.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="true"/> when the prompt shows no block (at the start, or after the aborts); <see langword="false"/> when a block is still open after the last abort.</returns>
	/// <remarks>Looks at the prompt, sends <c>abort</c> while it shows a block (at most four times), and looks once more after the last one, so a block that the last abort left is not reported as open.</remarks>
	private static async ValueTask<bool> AbortOpenBlocksAsync(DriverContext context, CancellationToken cancellationToken)
	{
		// One look more than there are aborts: the effect of the last abort is checked too.
		for (int attempt = 0; attempt <= MAX_ABORT_ATTEMPTS; attempt++)
		{
			_ = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
			if (!FortinetBlocks.ShowsBlock(context.CurrentPrompt))
			{
				return true;
			}

			if (attempt < MAX_ABORT_ATTEMPTS)
			{
				await context.WriteLineAsync(ABORT_COMMAND, cancellationToken).ConfigureAwait(false);
				RequireComplete(context, await context.ReadUntilAsync(DriverRead.ToPrompt(), cancellationToken).ConfigureAwait(false));
			}
		}

		return false;
	}
}
