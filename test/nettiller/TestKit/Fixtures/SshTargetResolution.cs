// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The outcome of looking for an SSH server: a target, or the reason there is none.
/// </summary>
/// <param name="Target">The target, or <see langword="null"/> when none is available.</param>
/// <param name="Reason">Why there is no target; <see langword="null"/> when there is one.</param>
/// <param name="IsFailure">
/// Whether the missing target is a failure and not a skip: the developer asked for a specific host (<c>NETTILLER_IT_HOST</c>) and it is not usable, or the throwaway container
/// could not be started on a Docker engine that answers, or it started but cannot be reached, or the fixture itself broke. None of these may go unnoticed as skipped tests; only a machine
/// with no Docker engine (and no host named) is a skip.
/// </param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Part of the public surface of the SSH target fixture that xunit injects into public test classes.")]
public sealed record SshTargetResolution(SshTarget? Target, string? Reason, bool IsFailure = false)
{
	/// <summary>Creates a resolution with a target.</summary>
	/// <param name="target">The target.</param>
	/// <returns>The resolution.</returns>
	public static SshTargetResolution Available(SshTarget target) => new(target, null);

	/// <summary>Creates a resolution without a target, to be reported as a skip.</summary>
	/// <param name="reason">Why there is no target.</param>
	/// <returns>The resolution.</returns>
	public static SshTargetResolution Unavailable(string reason) => new(null, reason);

	/// <summary>Creates a resolution without a target, to be reported as a failure.</summary>
	/// <param name="reason">Why the requested target is unusable.</param>
	/// <returns>The resolution.</returns>
	public static SshTargetResolution Failed(string reason) => new(null, reason, true);
}
