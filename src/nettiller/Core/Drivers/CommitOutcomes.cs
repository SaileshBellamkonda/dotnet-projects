// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The exceptions that say a commit line was written and the caller cannot rely on the state of the device.
/// </summary>
/// <remarks>
/// <para>
/// Once a commit line is written the device may act on it. A read that fails afterwards (the time ran out, the output limit was reached, the channel closed, a pattern ran out of match time on the reply), a prompt that does not return, a write that
/// finds the connection gone, and a failure to leave the configuration mode before the result is judged all leave the outcome unknown. They are raised as <see cref="DeviceCommitOutcomeUnknownException"/> instead of the exception
/// they are, which keeps a caller from retrying blindly: a mode failure would otherwise read as a rejected configuration, and a read timeout as a failure that is safe to repeat. A failure before the
/// commit line was written is none of this and stays what it is.
/// </para>
/// <para>
/// Once the commit has returned, the commit is confirmed. A step that fails after that inside the same send (leaving configuration mode, saving) is raised through
/// <see cref="CommitCompletedButLaterStepFailed"/>, with <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/> set. No message holds device output, command text, or the message of the
/// failure it wraps, which can embed a read pattern.
/// </para>
/// </remarks>
internal static class CommitOutcomes
{
	private const string VERIFY_ADVICE = "Verify the device configuration (for example read it again and compare its hash) before retrying; a blind retry can apply the change twice or restart a commit.";

	/// <summary>Runs a step that follows a written commit line and reports a failed read or write as an unknown commit outcome.</summary>
	/// <typeparam name="T">The result type of the step.</typeparam>
	/// <param name="step">The step: reads or writes that happen after the commit line was sent.</param>
	/// <returns>The result of <paramref name="step"/>.</returns>
	/// <exception cref="DeviceCommitOutcomeUnknownException">Thrown when the step fails with a
	/// <see cref="DeviceReadException"/> (a read timeout, the output limit, or a channel closed by the device), a
	/// <see cref="RegexMatchTimeoutException"/>, a <see cref="DevicePromptNotFoundException"/> (the prompt did not return,
	/// which a caller would otherwise retry), a <see cref="DeviceConnectionException"/> or an <see cref="IOException"/> (a
	/// write found the connection gone), or a <see cref="DeviceModeException"/> (leaving the configuration mode failed, so
	/// the result could not be judged).</exception>
	internal static async ValueTask<T> RunStepAsync<T>(Func<ValueTask<T>> step)
	{
		ArgumentNullException.ThrowIfNull(step);

		try
		{
			return await step().ConfigureAwait(false);
		}
		catch (DeviceReadException ex)
		{
			throw OutcomeUnknown(ex);
		}
		catch (RegexMatchTimeoutException ex)
		{
			// An expression outside the read engine (a mode rule on the prompt, the dirty marker) ran out of match time after the commit line was written.
			throw OutcomeUnknown(new DeviceReadException("Regular expression evaluation timed out.", ex) { IsRetriable = false });
		}
		catch (DevicePromptNotFoundException ex)
		{
			throw new DeviceCommitOutcomeUnknownException(
				$"The commit was sent, but the prompt did not return afterwards, so its result could not be confirmed and it may or may not have been applied. {VERIFY_ADVICE}",
				ex)
			{
				CommitConfirmed = false,
			};
		}
		catch (Exception ex) when (ex is DeviceConnectionException or IOException)
		{
			throw new DeviceCommitOutcomeUnknownException(
				$"The commit was sent, but the connection to the device was lost afterwards, so its result could not be confirmed and it may or may not have been applied. {VERIFY_ADVICE}",
				ex)
			{
				CommitConfirmed = false,
			};
		}
		catch (DeviceModeException ex)
		{
			throw new DeviceCommitOutcomeUnknownException(
				$"The commit was sent, but leaving configuration mode afterwards failed, so its result could not be confirmed and it may or may not have been applied. {VERIFY_ADVICE}",
				ex)
			{
				CommitConfirmed = false,
			};
		}
	}

	/// <summary>Creates the exception for a step that failed after the commit completed.</summary>
	/// <param name="failure">The failure of the later step; it becomes the inner exception.</param>
	/// <param name="step">What the later step was, for the message; a fixed phrase without device output or command text.</param>
	/// <returns>A <see cref="DeviceCommitOutcomeUnknownException"/> with <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/> set.</returns>
	internal static DeviceCommitOutcomeUnknownException CommitCompletedButLaterStepFailed(Exception failure, string step)
	{
		ArgumentNullException.ThrowIfNull(failure);
		ArgumentException.ThrowIfNullOrWhiteSpace(step);

		return new DeviceCommitOutcomeUnknownException(
			$"The commit completed but a later step failed ({step}). The change is on the device: do not retry it or roll it back blindly. Verify the device configuration (for example read it again and compare its hash) first.",
			failure)
		{
			CommitConfirmed = true,
			PartialOutput = failure switch
			{
				DeviceReadTimeoutException timeout => timeout.PartialOutput,
				DeviceCommitOutcomeUnknownException unknown => unknown.PartialOutput,
				_ => null,
			},
		};
	}

	/// <summary>Creates the exception for a read of the outcome of a written commit line that failed.</summary>
	/// <param name="failure">The failed read; it becomes the inner exception.</param>
	/// <returns>A <see cref="DeviceCommitOutcomeUnknownException"/> that is not confirmed, whose message says what kind of failure it was.</returns>
	internal static DeviceCommitOutcomeUnknownException OutcomeUnknown(DeviceReadException failure)
	{
		string reason = failure switch
		{
			DeviceReadTimeoutException => "the device did not report its outcome within the commit timeout",
			DeviceOutputLimitExceededException => "the device sent more output than the session may buffer while its outcome was awaited",
			{ InnerException: RegexMatchTimeoutException } => "a regular expression took too long to evaluate on its reply",
			_ => "the channel failed while waiting for the outcome",
		};
		return new DeviceCommitOutcomeUnknownException($"The commit was sent, but {reason}, so it may or may not have been applied. {VERIFY_ADVICE}", failure)
		{
			CommitConfirmed = false,
			PartialOutput = (failure as DeviceReadTimeoutException)?.PartialOutput,
		};
	}
}
