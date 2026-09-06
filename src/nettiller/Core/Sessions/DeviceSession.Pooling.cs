// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// What the session pool asks of a session: whether it may be used again, and whether it still answers.
/// </content>
public sealed partial class DeviceSession
{
	/// <summary>Gets whether the session can serve another call.</summary>
	/// <value>
	/// <see langword="true"/> when the session is ready (no operation runs and it is not closing), the engine can vouch for the shell (<see cref="IsShellStateKnown"/>), the channel is alive, and the last prompt
	/// was one of the user mode or the privileged mode: not a configuration mode and not a candidate, whose uncommitted state would be the next caller's. The session never switches its driver, so a session cannot have become a session of another platform.
	/// A session that redacts its output and may still owe the rest of a reply is not reused either, because the next caller would be given that rest.
	/// Nor is a session that wrote configuration lines which still wait for a commit, on a platform that applies lines only then: the commit of the next caller would apply them too. Closing it removes them where the candidate is private to the session; a
	/// shared candidate keeps them on the device. Only lines of a configuration send are known: lines typed as commands are not.
	/// </value>
	internal bool IsReusable => _state.State == SessionState.Ready && _transport.IsAlive && _context.Mode is PlatformMode.User or PlatformMode.Enable && !_context.ReplyOpen && !_linesStaged;

	/// <summary>Checks that the device still answers, by sending Enter and reading the prompt within a limit.</summary>
	/// <param name="limit">The time the prompt has to come in, measured on the clock of the session.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that returns <see langword="true"/> when the prompt came in time and the session is still reusable; <see langword="false"/> when the session is not reusable, the prompt did not come in
	/// time, or the channel failed. A session that fails the check is poisoned and its transport is aborted, so it must be closed.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	internal async Task<bool> IsResponsiveAsync(TimeSpan limit, CancellationToken cancellationToken = default)
	{
		if (!IsReusable)
		{
			return false;
		}

		using CancellationTokenSource bound = new(limit, _context.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, bound.Token);
		try
		{
			_ = await FindPromptAsync(linked.Token).ConfigureAwait(false);
			return IsReusable;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
		catch (Exception ex) when (ex is NetTillerException or IOException)
		{
			return false;
		}
	}
}
