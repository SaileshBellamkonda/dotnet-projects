// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the input of the <see cref="NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME"/> workflow, which
/// diagnoses and, optionally, remediates down interfaces on one device.
/// </summary>
/// <param name="Target">The device to inspect. Its <see cref="DeviceTargetV2.DeviceType"/> is used when set; otherwise the workflow detects it and names the detected type in every later call, including its child config pushes.</param>
/// <param name="Interfaces">
/// The interface names to inspect, for example <c>GigabitEthernet0/1</c>. At most <see cref="NetTillerWorkflowConstants.MAX_PORT_INTERFACES"/>,
/// each unique and matching a strict, injection-safe name grammar.
/// </param>
/// <remarks>
/// <para>
/// The flow is: resolve the device type, read every interface's status in one batch, classify each one, run the
/// diagnostic bundle for those that are not up (when <see cref="Actions"/> includes <see cref="PortDownActions.Diagnose"/>),
/// and, for those still down (when <see cref="Actions"/> includes <see cref="PortDownActions.Remediate"/>), apply the
/// guardrails, wait out <see cref="HoldDown"/>, and bounce the interface (shutdown, wait <see cref="BounceDelay"/>,
/// no-shutdown) up to <see cref="MaxBounceAttempts"/> times, each attempt as two child <c>NetTiller/Config/Push</c> runs,
/// polling for recovery and then for stability. Interfaces run one at a time (a device holds one session by default).
/// The workflow never faults on a device- or interface-level failure and sends no notification of its own; the
/// caller decides what to do with the result.
/// </para>
/// <para>
/// <b>Junos</b> shares its candidate configuration between sessions, so committing it can also commit
/// someone else's pending, unrelated change. Remediation there ends as
/// <see cref="PortDownOutcome.SkippedRequiresOptIn"/> (with the planned commands when <see cref="DryRun"/> is set)
/// unless <see cref="AllowSharedCandidateCommit"/> is set. <b>PAN-OS</b> shares its candidate too, but is diagnostics-only: it has no
/// interface state patterns, so every interface classifies as unknown and ends as <see cref="PortDownOutcome.Diagnosed"/> (diagnosis alone) or
/// <see cref="PortDownOutcome.Unverifiable"/> (with remediation) before that opt-in is consulted, and setting it changes nothing.
/// </para>
/// <para>
/// <b>Linux</b> has no reliable way to tell a data interface from the one the workflow itself depends on, and
/// bouncing it needs root. Remediation there ends as <see cref="PortDownOutcome.SkippedByPolicy"/> unless
/// <see cref="AllowPatterns"/> is set and the interface matches one of its patterns.
/// </para>
/// </remarks>
public sealed record PortDownInputV2(DeviceTargetV2 Target, IReadOnlyList<string> Interfaces) : BaseInput
{
	/// <summary>Gets or sets what the workflow does.</summary>
	/// <value>A <see cref="PortDownActions"/> value. Defaults to <see cref="PortDownActions.DiagnoseAndRemediate"/>.</value>
	public PortDownActions Actions { get; init; } = PortDownActions.DiagnoseAndRemediate;

	/// <summary>Gets or sets whether remediation only plans and reports the commands it would send, without sending them.</summary>
	/// <value><see langword="false"/> (the default) sends the commands; <see langword="true"/> reports them as <see cref="PortDownOutcome.Planned"/> instead.</value>
	public bool DryRun { get; init; }

	/// <summary>Gets or sets how long to wait, once, for an interface to recover on its own before the first bounce.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 30 seconds; zero skips the wait. Not waited in a dry run.</value>
	public TimeSpan HoldDown { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long to wait between the shutdown and the no-shutdown of one bounce.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 5 seconds.</value>
	public TimeSpan BounceDelay { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the greatest number of times an interface is bounced in one run.</summary>
	/// <value>An integer from 1 to 3. Defaults to 1.</value>
	public int MaxBounceAttempts { get; init; } = 1;

	/// <summary>Gets or sets how long to keep polling for an interface to come back up after a bounce, before the attempt is judged to have failed.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 60 seconds.</value>
	public TimeSpan RecoveryTimeout { get; init; } = TimeSpan.FromSeconds(60);

	/// <summary>Gets or sets the delay between recovery polls.</summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 5 seconds.</value>
	public TimeSpan RecoveryInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets how long an interface must stay up, once it recovers, before the bounce counts as a lasting fix.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerWorkflowConstants.MAX_TIMER_DAYS"/> days. Defaults to 30 seconds; zero skips the check.</value>
	public TimeSpan StabilizationPeriod { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets patterns that an interface name must match for remediation to run on it.</summary>
	/// <value>
	/// Regular expressions evaluated case-insensitively against the interface name, or <see langword="null"/> for no allow list
	/// (every interface not otherwise blocked is a candidate). Diagnosis always runs regardless of this list.
	/// </value>
	public IReadOnlyList<string>? AllowPatterns { get; init; }

	/// <summary>Gets or sets patterns that block an interface from remediation.</summary>
	/// <value>Regular expressions evaluated case-insensitively against the interface name, or <see langword="null"/> for none besides the built-in list.</value>
	public IReadOnlyList<string>? DenyPatterns { get; init; }

	/// <summary>
	/// Gets or sets whether the built-in deny list (management, loopback, VLAN and other switch virtual interfaces,
	/// tunnels, and port-channel or bundle interfaces) applies. It also gates a platform's own management-interface patterns
	/// (<c>PortPlatformProfile.ManagementInterfacePatterns</c>, for example <c>eth0</c> on FRRouting and <c>system0</c> on Nokia SR Linux).
	/// </summary>
	/// <value><see langword="true"/> (the default) applies them; <see langword="false"/> leaves blocking entirely to <see cref="DenyPatterns"/> and <see cref="AllowPatterns"/>.</value>
	public bool UseBuiltInDenyList { get; init; } = true;

	/// <summary>Gets or sets whether remediation may run on a platform whose candidate configuration is shared between sessions (Junos; PAN-OS never reaches this check, see the remarks).</summary>
	/// <value>
	/// <see langword="false"/> (the default) refuses remediation there: an interface ends as <see cref="PortDownOutcome.SkippedRequiresOptIn"/>,
	/// because committing the candidate could also commit someone else's pending, unrelated change. <see langword="true"/> allows it,
	/// accepting that risk. Diagnosis is never affected.
	/// </value>
	public bool AllowSharedCandidateCommit { get; init; }

	/// <summary>Gets or sets the retry policy for the read-only steps (the status read, the diagnostic bundle, and the read-only steps of each child configuration push).</summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }

	/// <summary>
	/// Computes a deterministic identifier for this run, for a caller to use as the child
	/// workflow's instance id and so avoid starting a second run while one is already in flight.
	/// </summary>
	/// <returns>
	/// An identifier of the form <c>nt-port:{name}:{hash}</c> that is the same for the same <see cref="Target"/> name and <see cref="DeviceTargetV2.ServiceKey"/>, <see cref="Actions"/>, <see cref="DryRun"/> and
	/// <see cref="Interfaces"/>, regardless of the order or letter case of the interfaces. A dry run, other actions or another credential domain therefore never deduplicate
	/// each other. A blank service key counts as none. Abbreviations are not expanded, so <c>Gi0/1</c> and <c>GigabitEthernet0/1</c> yield different identifiers.
	/// The identifier satisfies the workflow instance id rule for any device name: each character of the name outside the allowed set (a letter, a combining mark, a digit,
	/// <c>-</c>, <c>_</c>, <c>:</c> or <c>@</c>, in any script) becomes one <c>_</c>, an astral character such as an emoji counting as one, and the name part is cut to at most
	/// 200 UTF-16 code units, never inside a surrogate pair. An empty name gives an empty name part. The hash is computed from the original name, so two names that map to
	/// the same text, such as <c>r1/a</c> and <c>r1_a</c>, still have different identifiers.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when <see cref="Interfaces"/> is <see langword="null"/>.</exception>
	public string GetInstanceId()
	{
		if (Interfaces is null)
		{
			throw new InvalidOperationException($"{nameof(Interfaces)} is null, so the input has no instance id.");
		}

		string joined = string.Join('\u241F', Interfaces.Select(static name => name.Trim().ToUpperInvariant()).OrderBy(static name => name, StringComparer.Ordinal));

		// A blank key selects the unkeyed registration, as no key does. The length delimits the key, and -1 stands for the unkeyed registration,
		// so two different inputs never write the same text.
		string? serviceKey = string.IsNullOrWhiteSpace(Target.ServiceKey) ? null : Target.ServiceKey;

		// The name part of the id is mapped and cut, so the original name goes into the hash, delimited by its length like the key.
		string name = Target.Name ?? string.Empty;
		string run = string.Create(CultureInfo.InvariantCulture, $"{name.Length}\u241E{name}\u241E{serviceKey?.Length ?? -1}\u241E{serviceKey}\u241E{(int)Actions}\u241E{(DryRun ? 1 : 0)}\u241E{joined}");
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(run));
		return string.Create(CultureInfo.InvariantCulture, $"nt-port:{MapName(name)}:{Convert.ToHexString(hash)[..16]}");
	}

	/// <summary>The longest name part, in UTF-16 code units, which keeps the whole identifier far below the 255 the instance id rule allows.</summary>
	private const int MAXIMUM_NAME_PART_LENGTH = 200;

	private static string MapName(string name)
	{
		StringBuilder part = new(Math.Min(name.Length, MAXIMUM_NAME_PART_LENGTH));
		foreach (Rune rune in name.EnumerateRunes())
		{
			Rune mapped = InstanceIdRule.IsAllowed(rune) ? rune : new Rune('_');
			if (part.Length + mapped.Utf16SequenceLength > MAXIMUM_NAME_PART_LENGTH)
			{
				break;
			}

			part.Append(mapped.ToString());
		}

		return part.ToString();
	}
}
