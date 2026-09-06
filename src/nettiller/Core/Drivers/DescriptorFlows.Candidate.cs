// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The part of <see cref="DescriptorFlows"/> that looks after the candidate configuration: tell whether it holds uncommitted lines, discard them, and discard what a persistent candidate kept.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading the candidate.</b> A candidate is clean when the command that shows its difference prints nothing, or when the prompt no longer shows the dirty marker of the platform
/// (<see cref="CommitSpec.CandidateDiffCommand"/>, <see cref="CommitSpec.DirtyPattern"/>). The check fails closed: any text in the reply of the difference command, an error message included, reads as a
/// candidate that holds changes, so a device that rejects the command is never taken for clean. The echo of the command is always read first: without it a prompt left over from an earlier
/// command would end the read before the reply arrived, and the empty reply would read as clean.
/// </para>
/// <para>
/// <b>A persistent candidate.</b> A candidate that outlives the session keeps the lines of an earlier session. A platform that says so (<see cref="CommitSpec.DiscardOnEntry"/>,
/// <see cref="CommitSpec.DiscardOnExit"/>) has them discarded when the session enters the configuration mode from outside it and when it leaves, so a commit never commits someone else's lines and a session
/// never leaves lines behind. The engine never discards while the session is already in the mode, because a commit that follows staged lines in the same session commits them.
/// </para>
/// </remarks>
internal static partial class DescriptorFlows
{
	/// <summary>The message for a candidate configuration that still holds uncommitted lines after the session asked to discard them before leaving configuration mode.</summary>
	private const string DISCARD_ON_EXIT_FAILED_MESSAGE = "The device still reported uncommitted lines in the candidate configuration after the session asked to discard them before leaving configuration mode.";

	/// <summary>Determines whether the candidate configuration holds no uncommitted line.</summary>
	/// <param name="context">The context of the session, which is in the configuration mode.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns><see langword="true"/> for a clean candidate, <see langword="false"/> when it holds lines or the reply cannot be taken for an empty difference; <see langword="null"/> when the platform has no way to tell.</returns>
	internal static async ValueTask<bool?> CandidateIsCleanAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		CommitSpec commit = context.Descriptor.Commit;
		if (commit.CandidateDiffCommand is { } diff)
		{
			LineReply difference = await SendLineAsync(context, diff, [], null, cancellationToken, forceEcho: true).ConfigureAwait(false);
			return string.IsNullOrWhiteSpace(difference.Reply);
		}

		if (commit.DirtyPattern is not null)
		{
			// A platform that trusts the prompt of a reply has just read the one that shows the flag.
			if (!context.Descriptor.Prompt.TrustsReplyPrompt)
			{
				_ = await context.ProbePromptAsync(cancellationToken).ConfigureAwait(false);
			}

			return IsDirtyNow(context) == false;
		}

		return null;
	}

	/// <summary>Sends the discard command of the platform and reads the candidate again.</summary>
	/// <param name="context">The context of the session, which is in the configuration mode.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>What arrived while the command ran, and whether the candidate reads as clean afterwards (<see langword="null"/> when the platform has no way to tell).</returns>
	/// <exception cref="DeviceUnsupportedException">Thrown when the platform has no discard command.</exception>
	/// <remarks>The reply to the command is not what confirms the discard: a device that rejected the command prints an error and a prompt, and a wording nobody listed would read as a failure. Only a candidate that is clean afterwards is a confirmed discard.</remarks>
	internal static async ValueTask<(string Text, bool? Clean)> DiscardCandidateAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		string command = context.Descriptor.Commit.DiscardCommand
			?? throw new DeviceUnsupportedException($"Device type '{context.Descriptor.Name}' cannot discard its candidate configuration.");

		LineReply sent = await SendLineAsync(context, command, [], null, cancellationToken).ConfigureAwait(false);
		return (sent.Text, await CandidateIsCleanAsync(context, cancellationToken).ConfigureAwait(false));
	}

	// The candidate lines of an earlier session, discarded when the configuration mode is entered. The prompt of the entry is the one the caller just read.
	private static async ValueTask<string> DiscardOnEntryAsync(DriverContext context, CancellationToken cancellationToken)
	{
		CommitSpec commit = context.Descriptor.Commit;
		if (!commit.DiscardOnEntry)
		{
			return string.Empty;
		}

		return await DiscardLeftoverAsync(context, ModeFailureMessages.DISCARD_ON_ENTRY_FAILED_MESSAGE, cancellationToken).ConfigureAwait(false);
	}

	// The candidate lines of this session, discarded before the configuration mode is left; the device keeps them otherwise.
	private static async ValueTask<string> DiscardOnExitAsync(DriverContext context, CancellationToken cancellationToken)
	{
		CommitSpec commit = context.Descriptor.Commit;
		if (!commit.DiscardOnExit)
		{
			return string.Empty;
		}

		return await DiscardLeftoverAsync(context, DISCARD_ON_EXIT_FAILED_MESSAGE, cancellationToken).ConfigureAwait(false);
	}

	private static async ValueTask<string> DiscardLeftoverAsync(DriverContext context, string failureMessage, CancellationToken cancellationToken)
	{
		CommitSpec commit = context.Descriptor.Commit;

		// A candidate private to the session is dropped by the device, and a platform without a discard command has nothing to send.
		if (commit.Lifetime == CandidateLifetime.Session || string.IsNullOrEmpty(commit.DiscardCommand))
		{
			return string.Empty;
		}

		// The prompt the caller just read tells; otherwise the difference does. A platform that offers neither is discarded unconditionally.
		bool? dirty = IsDirtyNow(context);
		if (dirty is null && commit.CandidateDiffCommand is not null)
		{
			dirty = await CandidateIsCleanAsync(context, cancellationToken).ConfigureAwait(false) is false;
		}

		if (dirty == false)
		{
			return string.Empty;
		}

		(string text, bool? clean) = await DiscardCandidateAsync(context, cancellationToken).ConfigureAwait(false);
		if (clean == false)
		{
			throw new DeviceModeException(failureMessage) { Kind = DeviceModeKind.Config };
		}

		return text;
	}

	// Whether the last prompt shows the dirty marker; null when the platform's prompt does not show one.
	private static bool? IsDirtyNow(DriverContext context)
	{
		CommitSpec commit = context.Descriptor.Commit;
		return commit.DirtyPattern is { } pattern ? context.Pattern(pattern, commit.DirtyPatternOptions).IsMatch(context.PromptBlock) : null;
	}
}
