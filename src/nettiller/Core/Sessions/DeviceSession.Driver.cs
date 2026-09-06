// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>The message of the refusal of a driver operation whose result is not text on a session whose output is redacted.</summary>
	internal const string DRIVER_RESULT_REFUSED_MESSAGE =
		"This driver operation is not available while the output is redacted (NetTillerOptions.RedactCommandOutput): its result is not text, so what it takes from the device cannot be redacted.";

	/// <summary>Runs an operation that a driver built itself, under the rules of the session.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="operation">The operation, which gets the context of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the result of <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <remarks>
	/// A vendor driver whose operation has options of its own (a Junos commit with <c>and-quit</c>, a PAN-OS partial commit) cannot take them through <see cref="CommitRequest"/>. It builds the operation from its own
	/// options and runs it here, so the operation is one at a time, settles like a mode change, and is judged like any other: a failure that comes from the channel poisons the session, one that the device
	/// answered completely does not.
	/// </remarks>
	internal Task<T> RunDriverAsync<T>(Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(operation);
		ThrowIfDisposed();

		// A result that is not text can carry device text in a form the redaction cannot see, so a session that redacts its output runs only operations whose result is text; nothing is sent.
		if (_context.OutputRedaction is not null && typeof(T) != typeof(string))
		{
			throw ShellSafe(new DeviceUnsupportedException(DRIVER_RESULT_REFUSED_MESSAGE));
		}

		return RunAsync(
			_driver.Platform.Timing.ModeCheckSettle,
			async token =>
			{
				// The session cannot know which write of a driver's own operation changes the device, so each of them counts.
				_context.WatchChanges();
				T result = await operation(_context, token).ConfigureAwait(false);
				return result is string text ? (T)(object)_context.TakeReply(text) : result;
			},
			cancellationToken);
	}

	/// <summary>Runs a commit that a driver built itself, under the rules of the session.</summary>
	/// <param name="commit">The commit, which gets the context of the session and returns the output of the commit.</param>
	/// <param name="comment">The comment of the commit, which the write gate is asked about as the text of the commit, or <see langword="null"/> for a commit without one.</param>
	/// <param name="detail">What the commit asks for beyond its comment, which the write gate is told with it, or <see langword="null"/> for a plain commit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commit"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>It differs from <see cref="CommitAsync(CommitRequest, CancellationToken)"/> only in who builds the commit: the settle time, the one-at-a-time rule, the shell-state judgment and the question to the write gate are the same.</remarks>
	internal Task<string> CommitWithAsync(Func<DriverContext, CancellationToken, ValueTask<string>> commit, string? comment, CommitDetail? detail, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(commit);
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				// A commit that a driver builds from the options of its platform is the same step for the caller as CommitAsync: the gate is asked about it at the entry, with the comment as the text and the options of the platform that
				// the driver translated (label, replace, confirm time, partial scope) as the detail.
				await AdmitCommitAsync(comment, detail, token).ConfigureAwait(false);
				return _context.TakeReply(await CommitStepAsync(commit, applies: true, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	// A refusal the engine judged from a complete reply leaves the shell at a prompt: the session stays usable.
	private async ValueTask<string> CommitStepAsync(Func<DriverContext, CancellationToken, ValueTask<string>> commit, bool applies, CancellationToken cancellationToken)
	{
		// A commit that a driver writes itself changes the device from its first write on. A commit that runs a plan of the engine counts from its commit line instead (see DeviceDriver.CommitPlanAsync).
		if (applies)
		{
			_context.WatchChanges();
		}

		try
		{
			string output = await commit(_context, cancellationToken).ConfigureAwait(false);

			// A commit takes what is staged; a check applies nothing.
			_linesStaged &= !applies;
			return output;
		}
		catch (DeviceConfigException ex)
		{
			throw ShellSafe(ex);
		}
	}
}
