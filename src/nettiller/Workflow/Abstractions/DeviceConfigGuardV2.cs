// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Describes a check that runs before a configuration push so that a the workflow engine retry of the push is safe.
/// </summary>
/// <param name="Command">The read-only command whose output is tested, for example <c>show running-config | include ntp server</c>.</param>
/// <param name="SkipIfMatches">
/// A regular expression. When it matches the output of <paramref name="Command"/> the configuration is already in the
/// desired state and the push is skipped. <see langword="null"/> or empty to never skip.
/// </param>
/// <param name="RequireMatches">
/// A regular expression that the output of <paramref name="Command"/> must match for the push to proceed; when it does
/// not match, the push does not run and the step fails with <see cref="DeviceErrorCodes.VERIFY_FAILED"/>.
/// <see langword="null"/> or empty for no precondition.
/// </param>
/// <remarks>
/// <para>
/// The guard is <em>check-then-apply</em>: <see cref="SkipIfMatches"/> is evaluated first, then
/// <see cref="RequireMatches"/>, then the configuration is pushed. Because the workflow engine re-runs a failed or timed-out
/// step, a push that already succeeded on the device is detected by <see cref="SkipIfMatches"/> and not repeated.
/// </para>
/// <para>
/// Patterns are evaluated case-sensitively with <c>RegexOptions.Multiline</c> against the guard command's output, with
/// a match timeout. The guard command runs in the same device session that applies the configuration.
/// </para>
/// <para>
/// The redelivery of a step that already applied and committed its change is safe only with a guard whose <see cref="SkipIfMatches"/> pattern matches the state
/// after the change: the check runs before the first line is written, so it finds the change and sends nothing. A guard with only <see cref="RequireMatches"/>, or
/// a skip pattern that the changed device does not match, lets the lines be sent again, as does a push without a guard.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigRequestV2"/>
public sealed record DeviceConfigGuardV2(string Command, string? SkipIfMatches = null, string? RequireMatches = null);
