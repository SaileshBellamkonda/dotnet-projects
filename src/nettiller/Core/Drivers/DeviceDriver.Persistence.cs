// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

public abstract partial class DeviceDriver
{
	/// <summary>Saves the running configuration so that it survives a restart.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The save command, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the platform declares markers of success and the reply holds none; the exception carries no command text and no device output in its message.</exception>
	/// <exception cref="DeviceReadException">A read failed, or a pattern that judges the reply ran out of match time (the inner exception is then the <see cref="RegexMatchTimeoutException"/> and <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>).</exception>
	/// <remarks>
	/// The base implementation puts the session in the mode the save runs in (<see cref="SaveSpec.RunsIn"/>), writes the command, answers the confirmation the device asks for, leaves the mode again when
	/// the descriptor says so, and then judges the reply of the save alone: what leaving the mode prints is not evidence either way. A save that is refused therefore leaves the session where a save
	/// that worked would have left it.
	/// </remarks>
	protected internal virtual ValueTask<string> SaveAsync(DriverContext context, string? command, CancellationToken cancellationToken) =>
		SaveWithAnswerAsync(context, command, confirm: null, confirmResponse: null, cancellationToken);

	/// <summary>Saves the running configuration with the caller's own answer to the question of the device.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The save command, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="confirm"><see langword="false"/> when the device is not going to ask (the save is sent as a plain command, after a prompt probe, and nothing is answered); otherwise the descriptor decides.</param>
	/// <param name="confirmResponse">What is typed to the question, or <see langword="null"/> for the response of the descriptor; it is used only where the descriptor has a question.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the platform declares markers of success and the reply holds none.</exception>
	/// <exception cref="DeviceReadException">A read failed, or a pattern that judges the reply ran out of match time (the inner exception is then the <see cref="RegexMatchTimeoutException"/> and <see cref="NetTillerException.IsRetriable"/> is <see langword="false"/>).</exception>
	/// <remarks>
	/// The session calls it only when a caller names an answer; a driver that overrides <see cref="SaveAsync"/> keeps its own flow for the plain save. The base implementation of <see cref="SaveAsync"/> is this method without an answer.
	/// A driver in another assembly overrides it to change the answer (the letter a device reads) and calls the base implementation for the rest of the flow.
	/// </remarks>
	protected internal virtual async ValueTask<string> SaveWithAnswerAsync(DriverContext context, string? command, bool? confirm, string? confirmResponse, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		SaveSpec save = Descriptor.Save
			?? throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' does not support saving the configuration.");
		if (save.Confirm)
		{
			save = confirm == false
				? save with { Confirm = false, ConfirmPattern = null, ConfirmResponse = string.Empty, ProbePromptFirst = true }
				: save with { ConfirmResponse = confirmResponse ?? save.ConfirmResponse };
		}

		// Entering the mode the save runs in changes nothing, so a failure there stays what its type says; from the save command on, what is written counts.
		SessionContext? session = context as SessionContext;
		bool watched = session?.PauseWatching() ?? false;
		StringBuilder output;
		try
		{
			output = new(await EnterModeAsync(context, save.RunsIn, cancellationToken).ConfigureAwait(false));
		}
		finally
		{
			session?.ResumeWatching(watched);
		}

		LineReply sent = await DescriptorFlows.SendSaveAsync(context, save, command, cancellationToken).ConfigureAwait(false);
		output.Append(sent.Text);

		if (save.LeavesMode)
		{
			output.Append(await ExitConfigAsync(context, cancellationToken).ConfigureAwait(false));
		}

		DescriptorFlows.JudgeSave(context, save, string.IsNullOrWhiteSpace(command) ? save.Command : command, sent.Reply, output.ToString());
		return output.ToString();
	}

	/// <summary>Commits the candidate configuration.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="request">What the caller asks the commit to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model, or cannot honour the request.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line, or the request combines options the commit line cannot carry; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the reply holds no marker of success.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check, which applies nothing.</exception>
	/// <remarks>
	/// <para>
	/// The base implementation builds the commit line from <see cref="CommitSpec"/> and the request before it touches the device, so a request the platform refuses writes nothing. It then enters the
	/// configuration mode, writes the line, reads the reply up to the prompt (or a question it answers), and judges the reply. A vendor class whose commit has options of its own overrides this hook
	/// and runs its own plan through the same engine.
	/// </para>
	/// </remarks>
	protected internal virtual async ValueTask<string> CommitAsync(DriverContext context, CommitRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(request);

		return await CommitPlanAsync(context, DescriptorFlows.PlanCommit(Descriptor, request), cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Runs a commit plan: enters the configuration mode, writes the commit line, reads the reply, leaves the mode when the plan says so, and judges the reply.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="plan">The plan, built from the descriptor or by the driver itself.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output.</returns>
	/// <exception cref="ArgumentException">
	/// The plan cannot report success: it has no success pattern and <see cref="CommitPlan.EmptyReplyIsSuccess"/> is <see langword="false"/>; <see cref="ArgumentException.ParamName"/> is <c>plan</c>. This method wrote nothing; lines that the
	/// caller sent before it, such as those of a send with <see cref="ConfigOptions.CommitAfter"/>, are on the device and not committed.
	/// </exception>
	/// <exception cref="DeviceConfigException">The device reported an error, or the reply holds no marker of success.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply (a question, an error pattern, a success pattern) ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check, which applies nothing.</exception>
	/// <remarks>
	/// <para>
	/// A vendor class whose commit has options of its own builds the plan from them and runs it here, so the sending, the reading, the judging, and the cleaning up after a refusal are written once.
	/// <see cref="CommitAsync(DriverContext, CommitRequest, CancellationToken)"/> is this method after the plan of the descriptor is built. The method is not overridable: a driver builds the plan and the engine runs it. A commit that
	/// the session has to admit first (the write gate is asked about it) is started with <see cref="CommitWithAsync"/>, and a plan is built with <see cref="PlanOf"/> or by the driver itself.
	/// </para>
	/// <para>
	/// A plan needs at least one success pattern, or an empty reply that is a success. The reply is judged only after the commit line is written, so a plan with neither would apply the change and then report it as failed; it is refused
	/// first.
	/// </para>
	/// </remarks>
	protected async ValueTask<string> CommitPlanAsync(DriverContext context, CommitPlan plan, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(plan);
		DescriptorFlows.ThrowIfSuccessCannotBeReported(plan);

		// The engine knows which line commits: what it writes before that line (entering the mode) changes nothing, so a failure there stays what its type says. The line itself is counted where it is written.
		SessionContext? session = context as SessionContext;
		bool watched = session?.PauseWatching() ?? false;
		try
		{
			StringBuilder output = new(await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false));

			LineReply sent = await DescriptorFlows.SendCommitAsync(context, plan, cancellationToken).ConfigureAwait(false);
			output.Append(sent.Text);

			string reply = sent.Reply;
			if (plan.LeavesMode)
			{
				string left = await DescriptorFlows.AfterCommitAsync(plan, () => ExitConfigAsync(context, cancellationToken)).ConfigureAwait(false);
				output.Append(left);
				reply += left;
			}

			try
			{
				DescriptorFlows.JudgeCommit(context, plan, reply, output.ToString());
			}
			catch (DeviceConfigException)
			{
				// A refused commit leaves the lines in a candidate that outlives the session; they must not wait there for someone else's commit.
				await TryDiscardRefusedCommitAsync(context, cancellationToken).ConfigureAwait(false);
				throw;
			}

			return output.ToString();
		}
		finally
		{
			session?.ResumeWatching(watched);
		}
	}

	/// <summary>Brings the shell back to a place from which the session can go on, after the device rejected a line of a configuration send.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when there was nothing to leave.</returns>
	/// <exception cref="DeviceModeException">The shell could not be brought back; the session then cannot vouch for where it is.</exception>
	/// <remarks>
	/// <para>
	/// The session calls it when a line was rejected and the send was to leave the configuration mode, and when it refuses a send because the candidate already holds changes. A failure here (any exception) makes
	/// the state of the shell unknown, and the rejection still reaches the caller. The base implementation leaves the configuration mode (<see cref="ExitConfigAsync"/>).
	/// </para>
	/// <para>
	/// A platform without a configuration mode that keeps what a block of lines has collected until the block ends (FortiOS) overrides it to discard the open block: what the lines of a clean send do at their end
	/// is not what a rejected line should leave behind, and <see cref="ExitConfigAsync"/> cannot tell the two apart.
	/// </para>
	/// </remarks>
	protected internal virtual ValueTask<string> LeaveConfigAfterFailureAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return ExitConfigAsync(context, cancellationToken);
	}

	/// <summary>Types what a device needs in front of a command that it takes only in another scope of its command line.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="command">The command that is about to be sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the hook entered a scope, which <see cref="LeaveCommandScopeAsync"/> then leaves; <see langword="false"/> when it wrote nothing that has to be undone.</returns>
	/// <remarks>
	/// The session calls it for every command it sends (a configuration retrieval included), after the write gate admitted the command and not for a dry run. A failure here fails the command before it is sent. The base
	/// implementation enters no scope.
	/// </remarks>
	protected internal virtual ValueTask<bool> EnterCommandScopeAsync(DriverContext context, string command, CancellationToken cancellationToken) => ValueTask.FromResult(false);

	/// <summary>Leaves the scope that <see cref="EnterCommandScopeAsync"/> entered.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// The session calls it after the reply to the command, and after a failure of the command that left the shell at its prompt. It is not called after any other failure, because the session then writes nothing
	/// more. An implementation that cannot confirm that it left fails with an exception that leaves the state of the shell unknown.
	/// </remarks>
	protected internal virtual ValueTask LeaveCommandScopeAsync(DriverContext context, CancellationToken cancellationToken) => ValueTask.CompletedTask;

	/// <summary>Determines whether the candidate configuration holds no uncommitted change.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> only when the candidate reads as clean.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no way to tell whether its candidate holds changes.</exception>
	/// <remarks>
	/// The base implementation enters the configuration mode when the session is not in it and reads the candidate with <see cref="CommitSpec.CandidateDiffCommand"/> (an empty reply is clean) or, failing that,
	/// with <see cref="CommitSpec.DirtyPattern"/> against the prompt. It fails closed: any text in the reply, an error message included, reads as a candidate that holds changes.
	/// </remarks>
	protected internal virtual async ValueTask<bool> IsCandidateCleanAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (Descriptor.Commit.CandidateDiffCommand is null && Descriptor.Commit.DirtyPattern is null)
		{
			throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' cannot tell whether its candidate configuration holds uncommitted changes.");
		}

		_ = await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false);
		return await DescriptorFlows.CandidateIsCleanAsync(context, cancellationToken).ConfigureAwait(false) is true;
	}

	/// <summary>Discards the uncommitted changes of the candidate configuration and confirms that it is clean again.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the candidate reads as clean after the discard; <see langword="false"/> when it does not or when the platform cannot tell.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no discard command.</exception>
	/// <remarks>
	/// The session calls it after <see cref="IsCandidateCleanAsync"/> found the candidate clean at the start of the send and a line was rejected, so what it discards is what the send itself staged. The base
	/// implementation enters the configuration mode when the session is not in it (a platform that trusts the prompt of a
	/// reply, <see cref="PromptSpec.TrustsReplyPrompt"/>, goes by the last prompt it read) and sends
	/// <see cref="CommitSpec.DiscardCommand"/>. A discard command the device rejects does not throw: the candidate then
	/// still
	/// reads as changed, and the result is <see langword="false"/>.
	/// </remarks>
	protected internal virtual async ValueTask<bool> DiscardAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		if (string.IsNullOrEmpty(Descriptor.Commit.DiscardCommand))
		{
			throw new DeviceUnsupportedException($"Device type '{Descriptor.Name}' cannot discard its candidate configuration.");
		}

		// A platform that trusts the prompt of a reply knows from the last one whether the session is in the mode.
		if (!Descriptor.Prompt.TrustsReplyPrompt || context.Mode != Descriptor.Config?.TargetMode)
		{
			_ = await EnterConfigAsync(context, null, cancellationToken).ConfigureAwait(false);
		}

		(_, bool? clean) = await DescriptorFlows.DiscardCandidateAsync(context, cancellationToken).ConfigureAwait(false);
		return clean is true;
	}

	/// <summary>Works out how many of the leading lines of a send the device still holds, after the engine cleaned up a rejected line.</summary>
	/// <param name="rejected">The send, the rejected line, and what the cleanup achieved.</param>
	/// <returns>
	/// <see langword="null"/> when the device might hold more or fewer lines than the model says: a discard failed midway, leaving the mode failed, or a commit line was written among the lines;
	/// <c>0</c> for a confirmed discard, and for a candidate that the cleanup dropped (<see cref="RejectModel.DiscardsAll"/> and the mode was left); otherwise the number of lines before the rejected one.
	/// </returns>
	/// <remarks>
	/// The count follows from the candidate model of the descriptor and from what the cleanup did, not from what a driver remembers. A vendor class whose lines take effect in blocks (FortiOS) overrides it and
	/// counts from the lines of the send. A driver in another assembly overrides it the same way, with <see cref="RejectedSend"/> and <see cref="RejectionCleanup"/> as its input.
	/// </remarks>
	protected internal virtual int? RetainedLineCountAfterRejection(RejectedSend rejected)
	{
		ArgumentNullException.ThrowIfNull(rejected);

		if (rejected.DiscardFailed)
		{
			return null;
		}

		// The candidate is gone when the engine discarded it, or when it is private to the session and the engine left the mode; lines a commit line made live are not in it.
		bool discardsAll = Descriptor.Commit.Reject == RejectModel.DiscardsAll;
		if (rejected.DiscardConfirmed || (discardsAll && rejected.Cleanup == RejectionCleanup.Left))
		{
			return rejected.CommitLineSent ? null : 0;
		}

		return discardsAll && rejected.Cleanup == RejectionCleanup.Failed ? null : rejected.Index;
	}

	/// <summary>Runs a commit that the driver built itself under the rules of a session, after the session admitted it.</summary>
	/// <param name="session">The session the commit runs in.</param>
	/// <param name="commit">The commit, which gets the context of the session and returns the output of the commit; <see cref="CommitPlanAsync"/> is what it usually runs.</param>
	/// <param name="comment">The comment of the commit, which the write gate is asked about as the text of the commit, or <see langword="null"/> for a commit without one.</param>
	/// <param name="detail">What the commit asks for beyond its comment, which the write gate is told with it, or <see langword="null"/> for a plain commit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output of the commit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="commit"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>
	/// <para>
	/// The output is redacted on a session whose output is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>).
	/// </para>
	/// <para>
	/// It differs from <see cref="DeviceSession.CommitAsync(CommitRequest, CancellationToken)"/> only in who builds the commit: the settle time, the one-at-a-time rule, the judgment of the state of the shell and the question
	/// to the write gate are the same. Every commit that a driver builds starts here, so the write gate is asked at one place. This method supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected static Task<string> CommitWithAsync(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<string>> commit, string? comment, CommitDetail? detail, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(commit);

		return session.CommitWithAsync(commit, comment, detail, cancellationToken);
	}
}
