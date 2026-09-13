// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Decides whether remediation may run on an interface, and renders the commands it would send.
/// </summary>
/// <remarks>
/// Diagnosis is never gated by this policy; it applies to remediation only. The checks run in this order: whether the
/// platform's remediation is trusted at all (<see cref="PortPlatformProfile.SupportsRemediation"/>), the built-in deny
/// list (and the platform's own management interface, <see cref="PortPlatformProfile.ManagementInterfacePatterns"/>),
/// <see cref="PortDownInputV2.DenyPatterns"/>, <see cref="PortDownInputV2.AllowPatterns"/> (when supplied, an
/// interface must match one of its patterns), Linux's explicit-allow requirement
/// (<see cref="PortPlatformProfile.RequiresExplicitAllow"/>), and finally the shared-candidate opt-in
/// (<see cref="PortPlatformProfile.SharedCandidate"/>), which only Junos reaches: PAN-OS is diagnostics-only, so its interfaces always classify as
/// unknown and end before the policy is evaluated. Interface-name patterns are evaluated case-insensitively
/// with the same linear-time engine as device output, so a pathological pattern can never hang the orchestration.
/// </remarks>
internal static class PortDownPolicy
{
	private const RegexOptions OPTIONS = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

	// Interfaces a fleet cannot afford to have bounced by mistake: management (Cisco/Arista mgmt, Junos fxp/em/me/vme, Huawei MEth), loopback,
	// VLAN/SVI/IRB (including the Cisco "Vl" and Huawei Vlanif short forms and the BDI and Junos irb names), tunnel (including Junos st and
	// gr-/ip-/lt- tunnel interfaces), the port-channel/LAG aggregate names of the built-in platforms of the device library (Cisco Port-channel and its "Po"
	// short form, Juniper ae, IOS-XR Bundle-Ether and its "BE" short form, Huawei Eth-Trunk), and Null interfaces. A trailing sub-interface unit
	// (".100") is blocked along with its parent. Cisco's short forms Ma (EOS/ASA Management), Mg (MgmtEth) and Nu (Null) are included.
	private static readonly string[] _builtInDenyPatterns =
	[
		@"^(?:mgmt|management|meth)",
		@"^(?:ma|mg)\d",
		@"^(?:fxp|em|me|vme)\d+(?:\.\d+)?$",
		@"^(?:lo|loopback)\d*(?:\.\d+)?$",
		@"^(?:vlan|vlanif|vl|bdi)\d+$",
		@"^(?:irb|vlan)(?:\.\d+)?$",
		@"^(?:tunnel|tu|st|nve)\d+(?:\.\d+)?$",
		@"^(?:gr|ip|lt)-\d",
		@"^(?:port-channel|po|ae|bundle-ether|be|eth-trunk)\d+(?:\.\d+)?$",
		@"^null\d+$",
		@"^nu\d+$",
	];

	/// <summary>
	/// Decides whether remediation may run on an interface.
	/// </summary>
	/// <param name="input">The orchestration input.</param>
	/// <param name="profile">The interface's platform profile.</param>
	/// <param name="interfaceName">The interface name.</param>
	/// <param name="deviceName">The name the device reports for the interface, or <see langword="null"/> when unknown; the deny and allow lists are checked against it as well as <paramref name="interfaceName"/>, so an abbreviation cannot slip past a pattern written for the full name.</param>
	/// <returns>
	/// <see langword="null"/> when remediation may run; otherwise the outcome that explains why it may not
	/// (<see cref="PortDownOutcome.SkippedByPolicy"/> or <see cref="PortDownOutcome.SkippedRequiresOptIn"/>).
	/// </returns>
	public static PortDownOutcome? Evaluate(PortDownInputV2 input, PortPlatformProfile profile, string interfaceName, string? deviceName = null)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(profile);
		ArgumentNullException.ThrowIfNull(interfaceName);

		string[] names = deviceName is null || string.Equals(deviceName, interfaceName, StringComparison.OrdinalIgnoreCase) ? [interfaceName] : [interfaceName, deviceName];

		if (!profile.SupportsRemediation)
		{
			return PortDownOutcome.SkippedByPolicy;
		}

		if (input.UseBuiltInDenyList && (MatchesAnyName(names, _builtInDenyPatterns) || MatchesAnyName(names, profile.ManagementInterfacePatterns)))
		{
			return PortDownOutcome.SkippedByPolicy;
		}

		if (MatchesAnyName(names, input.DenyPatterns))
		{
			return PortDownOutcome.SkippedByPolicy;
		}

		if (input.AllowPatterns is { Count: > 0 } allow && !MatchesAnyName(names, allow))
		{
			return PortDownOutcome.SkippedByPolicy;
		}

		if (profile.RequiresExplicitAllow && input.AllowPatterns is not { Count: > 0 })
		{
			return PortDownOutcome.SkippedByPolicy;
		}

		return profile.SharedCandidate && !input.AllowSharedCandidateCommit ? PortDownOutcome.SkippedRequiresOptIn : null;
	}

	/// <summary>Renders the shutdown commands for one interface.</summary>
	/// <param name="profile">The interface's platform profile.</param>
	/// <param name="interfaceName">The interface name.</param>
	/// <returns>The commands, in order.</returns>
	public static IReadOnlyList<string> ShutdownCommands(PortPlatformProfile profile, string interfaceName)
	{
		ArgumentNullException.ThrowIfNull(profile);
		return Render(profile.ShutdownCommands, interfaceName);
	}

	/// <summary>Renders the no-shutdown commands for one interface.</summary>
	/// <param name="profile">The interface's platform profile.</param>
	/// <param name="interfaceName">The interface name.</param>
	/// <returns>The commands, in order.</returns>
	public static IReadOnlyList<string> NoShutdownCommands(PortPlatformProfile profile, string interfaceName)
	{
		ArgumentNullException.ThrowIfNull(profile);
		return Render(profile.NoShutdownCommands, interfaceName);
	}

	/// <summary>Combines patterns into one alternation, for a guard's single pattern string.</summary>
	/// <param name="patterns">The patterns; at least one.</param>
	/// <returns>The combined pattern.</returns>
	public static string CombinePatterns(IReadOnlyList<string> patterns)
	{
		ArgumentNullException.ThrowIfNull(patterns);
		return patterns.Count == 1 ? patterns[0] : string.Join('|', patterns.Select(static pattern => "(?:" + pattern + ")"));
	}

	/// <summary>
	/// Decides whether a child configuration push's result leaves the device in a state that needs an operator's review before anything is
	/// sent to it again.
	/// </summary>
	/// <param name="result">The child push's result.</param>
	/// <returns>
	/// <see langword="true"/> when the device's state is unconfirmed (<see cref="ConfigPushOutcome.Unknown"/>) or the push failed with the change, or part of it, still on the
	/// device (<see cref="ConfigPushOutcome.Failed"/> with <see cref="ConfigPushResultV2.ChangeApplied"/> or <see cref="ConfigPushResultV2.PartiallyApplied"/>: a verification that never
	/// passed with no rollback to run, a rollback that did not succeed, a line rejected after earlier ones); <see langword="false"/> otherwise.
	/// </returns>
	/// <remarks>These are the pushes that end with the device in an unknown state (<see cref="NetTillerRollbackOutcome.Unknown"/>): a failed and uncertain end that is never reported as a clean failure.</remarks>
	public static bool RequiresOperatorAfter(ConfigPushResultV2 result)
	{
		ArgumentNullException.ThrowIfNull(result);
		return result.Outcome is ConfigPushOutcome.Unknown || (result.Outcome is ConfigPushOutcome.Failed && (result.PartiallyApplied || result.ChangeApplied));
	}

	private static IReadOnlyList<string> Render(IReadOnlyList<Func<string, string>> templates, string interfaceName)
		=> [.. templates.Select(template => template(interfaceName))];

	private static bool MatchesAnyName(string[] names, IReadOnlyList<string>? patterns)
	{
		foreach (string name in names)
		{
			if (MatchesAny(name, patterns))
			{
				return true;
			}
		}

		return false;
	}

	private static bool MatchesAny(string name, IReadOnlyList<string>? patterns)
	{
		if (patterns is null)
		{
			return false;
		}

		foreach (string pattern in patterns)
		{
			if (!string.IsNullOrEmpty(pattern) && Regex.IsMatch(name, pattern, OPTIONS, Regex.InfiniteMatchTimeout))
			{
				return true;
			}
		}

		return false;
	}
}
