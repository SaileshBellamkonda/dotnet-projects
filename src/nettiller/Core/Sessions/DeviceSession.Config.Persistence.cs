// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Saves the running configuration.</summary>
	/// <param name="command">The save command, or <see langword="null"/> or blank for the one of the platform.</param>
	/// <param name="confirm"><see langword="false"/> when the device is not going to ask for confirmation; <see langword="null"/> to leave it to the platform.</param>
	/// <param name="confirmResponse">What is typed to the confirmation question, or <see langword="null"/> for the answer of the platform.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the save.</returns>
	/// <exception cref="ArgumentException"><paramref name="command"/> or <paramref name="confirmResponse"/> is not one line of printable text; nothing was sent.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no save command, the session holds configuration lines that are not committed, or the write gate refused the save.</exception>
	/// <exception cref="DeviceConfigException">The device refused the save or did not report success; the session is still usable.</exception>
	/// <exception cref="ObjectDisposedException">The session is disposed.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	internal Task<string> SaveConfigAsync(string? command = null, bool? confirm = null, string? confirmResponse = null, CancellationToken cancellationToken = default)
	{
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				if (command is not null)
				{
					ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(command, nameof(command)));
				}

				if (confirmResponse is not null)
				{
					ValidateBeforeSending(() => CommandText.ThrowIfNotSingleLine(confirmResponse, nameof(confirmResponse)));
				}

				ValidateBeforeSending(ThrowIfASaveWouldNotHoldTheStagedLines);
				await AdmitAsync(WriteKind.Save, command?.TrimEnd() ?? string.Empty, token).ConfigureAwait(false);

				return _context.TakeReply(await SaveStepAsync(command, confirm, confirmResponse, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	// The save of a call and of a send. The write gate was asked before: for a send, together with its lines.
	private async ValueTask<string> SaveStepAsync(string? command, bool? confirm, string? confirmResponse, CancellationToken cancellationToken)
	{
		_context.WatchChanges();
		try
		{
			return confirm is null && confirmResponse is null
				? await _driver.SaveAsync(_context, command, cancellationToken).ConfigureAwait(false)
				: await _driver.SaveWithAnswerAsync(_context, command, confirm, confirmResponse, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceConfigException ex)
		{
			// The device answered the save in full: the shell is at its prompt.
			_ = ShellSafe(ex);
			throw;
		}
	}

	/// <summary>Commits the candidate configuration.</summary>
	/// <param name="comment">An optional commit comment.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line of the platform; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	public Task<string> CommitAsync(string? comment = null, CancellationToken cancellationToken = default) =>
		CommitAsync(new CommitRequest { Comment = comment }, cancellationToken);

	/// <summary>Commits the candidate configuration and waits for the outcome for a time of the caller's choosing.</summary>
	/// <param name="comment">An optional commit comment.</param>
	/// <param name="commitTimeout">The time to wait for each reply of the commit, or <see langword="null"/> for the platform's; zero waits without a limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="commitTimeout"/> is negative; thrown before the task is returned, because a wait that is refused after the commit line is written would fail as a read error.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model.</exception>
	/// <exception cref="ArgumentException">The comment cannot be placed on the commit line of the platform; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device did not report the outcome within <paramref name="commitTimeout"/>, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	public Task<string> CommitAsync(string? comment, TimeSpan? commitTimeout, CancellationToken cancellationToken = default)
	{
		if (commitTimeout is { } timeout)
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(commitTimeout));
		}

		return CommitAsync(new CommitRequest { Comment = comment, Timeout = commitTimeout }, cancellationToken);
	}

	/// <summary>Commits, checks, or trial-commits the candidate configuration.</summary>
	/// <param name="request">What the commit is to be.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the output of the commit.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no commit model, or cannot honour the request; nothing was sent.</exception>
	/// <exception cref="ArgumentException">The request combines options the commit line cannot carry, or its comment cannot be placed on it; nothing was sent.</exception>
	/// <exception cref="DeviceConfigException">The device refused the commit; the session is still usable.</exception>
	/// <exception cref="DeviceCommitOutcomeUnknownException">After the commit line was written the device stopped answering, or a pattern that reads or judges its reply ran out of match time; the commit may or may not have been applied.</exception>
	/// <exception cref="DeviceReadException">The same failures of a check (<see cref="CommitRequest.Check"/>), which applies nothing. A commit that a driver of the host's own writes without a commit plan raises its failures as they are, and none of them is retriable from its first write on.</exception>
	/// <exception cref="DeviceUnsupportedException">The write gate of the session refused the commit (see <see cref="DeviceConnectionOptions.WriteGate"/>); nothing was sent.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</remarks>
	[OverloadResolutionPriority(-1)]
	public Task<string> CommitAsync(CommitRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				// The commit is asked about here, where the caller hands it over: the comment is the text, a confirm time is the detail, and a commit with neither is an item with an empty text and no detail, so that a gate can refuse
				// every commit. The commit that a send asks for with CommitAfter is part of the list that the send asks about before its first line, and does not come through here.
				await AdmitCommitAsync(request, token).ConfigureAwait(false);
				return _context.TakeReply(await CommitStepAsync(request, token).ConfigureAwait(false));
			},
			cancellationToken);
	}

	private ValueTask<string> CommitStepAsync(CommitRequest request, CancellationToken cancellationToken) =>
		CommitStepAsync((context, token) => _driver.CommitAsync(context, request, token), applies: !request.Check, cancellationToken);
}
