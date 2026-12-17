// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Drivers;

public abstract partial class DeviceDriver
{
	/// <summary>Runs an operation that the driver built itself under the rules of a session: one at a time, settled like a mode change, and judged like any other operation.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="session">The session the operation runs in.</param>
	/// <param name="operation">The operation, which gets the context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceUnsupportedException">The output of the session is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>) and the result is not text; nothing was sent.</exception>
	/// <remarks>
	/// <para>
	/// A text that the operation returns is redacted on a session whose output is redacted.
	/// </para>
	/// <para>
	/// A failure that comes from the channel poisons the session, and one that the device answered completely does not. Unlike <see cref="CommitWithAsync"/> this method does not ask the write gate of the session: an operation that writes
	/// a configuration or commits is started with the wrapper that admits it, and this one is meant for reads and for the steps that lead to a mode. The session cannot tell which of its writes changes the device, so
	/// from the first write that holds more than white space no failure of the operation is retriable (<see cref="NetTillerException.IsRetriable"/>), and its impact is not <see cref="DeviceStateImpact.None"/> unless the device confirmed that it holds nothing
	/// of what was sent. An Enter alone does not count, and a failure before such a write, while a prompt is found for instance, keeps the values of its type. This method supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	protected static Task<T> RunDriverAsync<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(operation);

		return session.RunDriverAsync(operation, cancellationToken);
	}

	/// <summary>Fails a read that reached the output limit: a flow never draws a conclusion from truncated text.</summary>
	/// <param name="context">The context of the session, which knows the limit that applied.</param>
	/// <param name="result">The result of a read.</param>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="result"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The read was truncated; the exception names the limit of the session.</exception>
	protected static void RequireComplete(DriverContext context, DriverReadResult result)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(result);

		DescriptorFlows.RequireComplete(context, result);
	}

	/// <summary>Builds a plan from the commit part of a descriptor: the parts that depend on the request are arguments, the rest is the description's.</summary>
	/// <param name="spec">The commit part of the descriptor, which says whether the engine probes the prompt first and leaves the mode after the line.</param>
	/// <param name="line">The commit line.</param>
	/// <param name="variant">What kind of commit the line is.</param>
	/// <param name="timeout">The wait for each reply.</param>
	/// <param name="successPatterns">The markers of success.</param>
	/// <param name="emptyReplyIsSuccess">Whether an empty reply is a success.</param>
	/// <param name="questions">The questions the commit may ask.</param>
	/// <returns>The plan. Nothing has been sent.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="spec"/>, <paramref name="line"/>, <paramref name="successPatterns"/> or <paramref name="questions"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout"/> is zero or negative (see <see cref="CommitPlan.Timeout"/>).</exception>
	/// <exception cref="ArgumentException"><paramref name="line"/> is blank or not one line of printable text (see <see cref="CommitPlan.Line"/>), or a success pattern or a question cannot be used (see <see cref="CommitPlan.SuccessPatterns"/> and <see cref="CommitPlan.Questions"/>).</exception>
	/// <remarks>A plan with no success pattern and <paramref name="emptyReplyIsSuccess"/> <see langword="false"/> is built, and <see cref="CommitPlanAsync"/> refuses it.</remarks>
	protected static CommitPlan PlanOf(CommitSpec spec, string line, CommitVariant variant, TimeSpan timeout, IReadOnlyList<string> successPatterns, bool emptyReplyIsSuccess, IReadOnlyList<CommitQuestion> questions)
	{
		ArgumentNullException.ThrowIfNull(spec);
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(successPatterns);
		ArgumentNullException.ThrowIfNull(questions);

		return DescriptorFlows.PlanOf(spec, line, variant, timeout, successPatterns, emptyReplyIsSuccess, questions);
	}

	/// <summary>Converts a wait to what a read takes: zero means without a limit.</summary>
	/// <param name="timeout">The wait; zero means without a limit.</param>
	/// <returns>A positive time budget.</returns>
	protected static TimeSpan ReadBudget(TimeSpan timeout) => DescriptorFlows.ReadBudget(timeout);

	/// <summary>Runs the setup steps of the platform, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the last step is done.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <remarks>The steps are run exactly as the base implementation of <see cref="PrepareAsync"/> runs them: the echo, the reply, the settle, and the search for the prompt after a step that asks for it.</remarks>
	protected static ValueTask RunSetupAsync(DriverContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.RunSetupAsync(context, cancellationToken);
	}

	/// <summary>Runs setup steps that a platform keeps beside the list of its descriptor, in order.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="steps">The steps.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the last step is done.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="steps"/> is <see langword="null"/>.</exception>
	/// <remarks>The steps are run exactly as the steps of <see cref="PlatformDescriptor.Setup"/> are. A platform whose preparation needs a step where the list cannot put it keeps the step as data of its own and runs it here.</remarks>
	protected static ValueTask RunStepsAsync(DriverContext context, IReadOnlyList<SetupStep> steps, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(steps);

		return DescriptorFlows.RunStepsAsync(context, steps, cancellationToken);
	}

	/// <summary>Pairs the read pattern of each question with the question, so that the pattern a read matched leads back to the question it asked.</summary>
	/// <typeparam name="T">The kind of question.</typeparam>
	/// <param name="questions">The questions, in the order their patterns are tried: where two wordings match at the same place, the read takes the one listed first.</param>
	/// <param name="patternOf">Gives the regular expression of a question and the options it is evaluated with.</param>
	/// <param name="settle">The quiet period after a match of the patterns, or <see langword="null"/> for the settle time of the read.</param>
	/// <returns>The questions by their patterns. The patterns are compared by reference and enumerate in the order of <paramref name="questions"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="questions"/> or <paramref name="patternOf"/> is <see langword="null"/>.</exception>
	protected static Dictionary<ReadPattern, T> QuestionMap<T>(IEnumerable<T> questions, Func<T, (string Pattern, RegexOptions Options)> patternOf, TimeSpan? settle = null)
	{
		ArgumentNullException.ThrowIfNull(questions);
		ArgumentNullException.ThrowIfNull(patternOf);

		return DescriptorFlows.QuestionMap(questions, patternOf, settle);
	}

	/// <summary>Creates the read of the echo of a line that was just written.</summary>
	/// <param name="line">The line.</param>
	/// <param name="timeout">The time the echo may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <returns>A request that ends at the text of the line and does not settle.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
	protected static DriverRead EchoOf(string line, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(line);

		return DescriptorFlows.EchoOf(line, timeout);
	}

	/// <summary>Enters the privileged (enable) mode with a failure message of the driver's own.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="command">The command that enters the mode, or <see langword="null"/> for the one of the descriptor.</param>
	/// <param name="failureMessage">The message of the exception thrown when the mode was not reached.</param>
	/// <param name="probeAfter">
	/// <see langword="true"/> to find the base prompt again when the platform asks for it and to look at the prompt once more at the end of the flow; <see langword="false"/> when the prompt that ended the last read is the answer
	/// (a platform that takes the mode from the prompt that ends a reply), so nothing is rebased or probed and the mode is the one the context holds.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the device output; empty when the session was already privileged or the platform has no privileged mode.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="failureMessage"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceModeException">The session is not privileged after the flow.</exception>
	/// <remarks>The base implementation of <see cref="EnterEnableAsync(DriverContext, string?, CancellationToken)"/> is this flow with <see cref="EnableFailureMessage"/>.</remarks>
	protected static ValueTask<string> EnterEnableAsync(DriverContext context, string? command, string failureMessage, bool probeAfter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(failureMessage);

		return DescriptorFlows.EnterEnableAsync(context, command, failureMessage, probeAfter, cancellationToken);
	}

	/// <summary>Determines whether a mode is one in which the session has privileges: the privileged mode, or a configuration mode entered from it.</summary>
	/// <param name="mode">The mode.</param>
	/// <returns><see langword="true"/> for the privileged, configuration, and candidate modes.</returns>
	protected static bool IsPrivileged(PlatformMode mode) => DescriptorFlows.IsPrivileged(mode);

	/// <summary>Writes one line and reads its reply.</summary>
	/// <param name="context">The context of the session.</param>
	/// <param name="line">The line.</param>
	/// <param name="stops">The patterns, besides the prompt of the platform, that end the read of the reply, in priority order.</param>
	/// <param name="timeout">The time the reply may take, or <see langword="null"/> for the read timeout of the session.</param>
	/// <param name="forceEcho">Whether the echo is read although the connection turned the verification of the echo off: a verdict that rests on an empty reply needs the reply to start where this line's reply starts.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns everything that arrived, in order: the echo, the reply, and the prompt that ended the read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="line"/> or <paramref name="stops"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit before the end of the reply.</exception>
	protected static async ValueTask<string> SendLineAsync(DriverContext context, string line, IReadOnlyList<ReadPattern> stops, TimeSpan? timeout, bool forceEcho = false, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(stops);

		LineReply sent = await DescriptorFlows.SendLineAsync(context, line, stops, timeout, cancellationToken, forceEcho).ConfigureAwait(false);
		return sent.Text;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Discarding the lines of a refused commit is best effort; the refusal is the failure that must reach the caller.")]
	private async ValueTask TryDiscardRefusedCommitAsync(DriverContext context, CancellationToken cancellationToken)
	{
		if (Descriptor.Commit is not { Lifetime: CandidateLifetime.Persistent, DiscardCommand.Length: > 0 })
		{
			return;
		}

		try
		{
			_ = await DiscardAsync(context, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			NetTillerLog.IgnoredFailure(context.Logger, ex, Descriptor.Name);
		}
	}

	private ValueTask<string> EnterModeAsync(DriverContext context, PlatformMode? mode, CancellationToken cancellationToken) => mode switch
	{
		PlatformMode.Enable => EnterEnableAsync(context, null, cancellationToken),
		PlatformMode.Config or PlatformMode.Candidate => EnterConfigAsync(context, null, cancellationToken),
		_ => ValueTask.FromResult(string.Empty),
	};

	/// <summary>Leaves the device in the state the session found it in and ends the session on the device.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> representing the asynchronous operation.</returns>
	/// <remarks>
	/// The session calls it from its close, only while the state of the shell is known. The base implementation leaves a mode the session itself did not log in to (best effort: a failure there
	/// never prevents the logout) and writes the logout command of the descriptor.
	/// </remarks>
	protected internal virtual ValueTask CleanupAsync(DriverContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		return DescriptorFlows.CleanupAsync(context, cancellationToken);
	}
}
