// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// The settings of the lockout guard: how many refusals of the credentials by a device it tolerates, how long it then refuses further attempts, and how many pairs of device and credentials it keeps a count for.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container, because the connection guards of a container do: they are the options without a name. <see cref="LockoutGuardBuilderExtensions.AddLockoutGuard"/> registers them with their
/// validation at application start, and <see cref="LockoutGuardBuilderExtensions.UpdateLockoutGuard"/> changes them. The verb binds no configuration section of its own; a host that wants the values from configuration binds them
/// itself, for example <c>services.Configure&lt;LockoutGuardOptions&gt;(configuration.GetSection("..."))</c>. The options are read once, when the guard is first resolved, so a change after that is not seen. An invalid value fails the
/// validation of the options, at application start, with a message that names the option and its limits and never its value.
/// </para>
/// <para>
/// <b>The defaults are provisional.</b> The values are chosen to stay under the thresholds that network devices ship with, which are usually five failed logins or more, and they are for the owner to confirm: three refusals, a cooldown of
/// fifteen minutes, and room for 16384 pairs of device and credentials. The number three assumes that one attempt is one failed login on the device. One SSH attempt can try a key, a password and keyboard-interactive in turn, and it counts once
/// here, so on a device that counts every method three refusals can mean up to nine failed logins on the device: choose the limit for the devices of the fleet.
/// </para>
/// <para>
/// <b>What the guard counts.</b> Only attempts that reached the device and were refused the credentials (<see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/>). A connect that failed for another reason, such as a timeout, a refused
/// connection, a missing secret or a decoder error, is not counted, and neither is an attempt that was canceled or never made. A count never decays by time: it ends only with a connection, a reset
/// (<see cref="ILockoutGuard.Reset"/>) or the removal of its entry to make room, so a refusal that comes a week after the last one is the next one in a row.
/// </para>
/// <para>
/// <b>Sizing the table.</b> Set <see cref="MaxTrackedEntries"/> at least to the number of devices that can fail with a bad credential within one sweep of the fleet. When the table is full, a new pair may take the place only of a pair that is not
/// in a cooldown and has not been counted for at least one cooldown, and among those of the pair that was counted longest ago; when there is none, the new pair is not counted (it fails open), so the pairs that are in the table keep their counts and reach
/// the limit. A pair that is tried less often than once per cooldown gains little from the guard, so it may be replaced. A fleet that is larger than the table is not guarded as a whole: the pairs beyond the table are not counted until an entry has been idle for a
/// cooldown. Both are reported: every replacement and every pair that is not counted is one measurement of the counter <c>nettiller.lockout.overflows</c> (the outcome <c>replaced</c> or <c>untracked</c>, no other tag), and the first pair that is not counted after the table had room writes one Warning message with event id 14006 and the capacity. A host that sees <c>untracked</c> measurements has a table that is too small for its fleet.
/// </para>
/// </remarks>
public sealed class LockoutGuardOptions
{
	/// <summary>The most refusals <see cref="MaxRefusals"/> can be.</summary>
	internal const int MAX_REFUSALS_LIMIT = 100;

	/// <summary>The most pairs <see cref="MaxTrackedEntries"/> can be.</summary>
	internal const int MAX_TRACKED_ENTRIES_LIMIT = 65536;

	/// <summary>Gets or sets the number of consecutive refusals by the device, for one device and one set of credentials, after which the guard refuses further attempts for them.</summary>
	/// <value>From 1 to 100. The default is 3: the third refusal in a row starts the cooldown.</value>
	public int MaxRefusals { get; set; } = 3;

	/// <summary>Gets or sets how long the guard refuses attempts for a device and credentials once the refusals reached <see cref="MaxRefusals"/>.</summary>
	/// <value>A time from one second to 24 hours. The default is fifteen minutes. The cooldown is measured on the <see cref="TimeProvider"/> of the container.</value>
	public TimeSpan Cooldown { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Gets or sets the most pairs of a device and a set of credentials the guard keeps a count for at once.</summary>
	/// <value>From 1 to 65536. The default is 16384. When the limit is reached, a new pair takes the place of a pair that is not in a cooldown and has not been counted for at least one cooldown (the one that was counted longest ago); when there is none, the new pair is not counted. See the remarks for the size of the table.</value>
	public int MaxTrackedEntries { get; set; } = 16384;
}
