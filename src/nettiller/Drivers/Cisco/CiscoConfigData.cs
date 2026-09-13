// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The configuration data of the Cisco platforms: the four config families (IOS, IOS XR, NX-OS and ASA), the switches that send three device type names to them, and the rules that drop the lines a device prints with the time it changed, the
/// size it holds or a marker that flips with unsaved edits. The verb that adds a driver puts the data of its family in force through the public verbs of NetTiller.Core, and the verb that removes the driver takes the rules out again.
/// </summary>
/// <remarks>
/// <para>
/// A family is named after the platform it belongs to (<c>ios</c>, <c>iosxr</c>, <c>nxos</c>, <c>asa</c>) and is set on the description of the platform (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the
/// rules of the family to the configuration of the platform. The rule that drops the progress message before the configuration is one rule for each of the two families that print it. Each pattern describes a line shape of the platform family and carries the
/// inline option for letter case, because a rule of a family is compiled without it. The evidence of each rule says what the device prints and why the line differs between two reads of an unchanged configuration.
/// </para>
/// <para>
/// Three names are switched to a family because no description covers them or because the name of a platform is only the start of the name: the device type <c>cisco_ftd</c> is an ASA, and a name that starts with <c>cisco_ios</c> or <c>cisco_xe</c> and names no
/// platform (<c>cisco_ios_lab</c>) is an IOS. The core has no verb that takes a switch out again, so the verbs that remove a driver leave the switches of its family in force: a device type of such a name still resolves to its family, which then has no rule, and not to the family
/// that stands for every family. A device type that names a platform resolves to the family of the platform first, whatever the switches say. The rows that mask the secrets of a Cisco configuration stay in NetTiller.Core: they are not part of the data of this package.
/// </para>
/// <para>
/// The verbs that add a driver put the data of its family in force with <see cref="AddRules"/> on every call: that puts the rules back when a host removed the driver and adds it again, and changes nothing and writes nothing while they are in force. The verbs that remove a driver take the
/// rules of its family out with <see cref="RemoveRules"/>; the verbs of the drivers scope that remove a driver by key or by group leave them in force.
/// </para>
/// </remarks>
internal static class CiscoConfigData
{
	/// <summary>The name of the config family of IOS, IOS XE and the IOS wireless controller.</summary>
	internal const string IOS_FAMILY_NAME = "ios";

	/// <summary>The name of the config family of IOS XR.</summary>
	internal const string IOS_XR_FAMILY_NAME = "iosxr";

	/// <summary>The name of the config family of NX-OS.</summary>
	internal const string NX_OS_FAMILY_NAME = "nxos";

	/// <summary>The name of the config family of the ASA and the FTD.</summary>
	internal const string ASA_FAMILY_NAME = "asa";

	/// <summary>The device type that no description covers and that is an ASA.</summary>
	internal const string FTD_DEVICE_TYPE = "cisco_ftd";

	/// <summary>The prefix of the device types that are an IOS although they name no platform (<c>cisco_ios_lab</c>).</summary>
	internal const string IOS_PREFIX = "cisco_ios";

	/// <summary>The prefix of the device types that are an IOS XE although they name no platform.</summary>
	internal const string IOS_XE_PREFIX = "cisco_xe";

	/// <summary>The pattern of the rule <c>ios.building-configuration</c>.</summary>
	internal const string BUILDING_CONFIGURATION_PATTERN = @"(?i)^\s*Building configuration\.\.\.\s*$";

	/// <summary>The pattern of the rule <c>ios.current-configuration-bytes</c>.</summary>
	internal const string CURRENT_CONFIGURATION_BYTES_PATTERN = @"(?i)^\s*Current configuration\s*:\s*\d+\s+bytes\s*$";

	/// <summary>The pattern of the rule <c>ios.using-bytes</c>.</summary>
	internal const string USING_BYTES_PATTERN = @"(?i)^\s*Using \d+ out of \d+ bytes\b.*$";

	/// <summary>The pattern of the rule <c>ios.last-configuration-change</c>.</summary>
	internal const string IOS_CHANGE_STAMP_PATTERN = @"(?i)^\s*! (?:Last configuration change at \d{2}:\d{2}:\d{2} \S{1,16} (?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) {1,3}\d{1,2} \d{4}(?: by \S{1,64})?|No configuration change since last restart)\s*$";

	/// <summary>The pattern of the rule <c>iosxr.last-configuration-change</c>.</summary>
	internal const string IOS_XR_CHANGE_STAMP_PATTERN = @"(?i)^\s*!! Last configuration change at (?:\d{2}:\d{2}:\d{2} \S{1,16} " + IOS_XR_STAMP_DAY_AND_MONTH + @" \d{2} \d{4}|" + IOS_XR_STAMP_DAY_AND_MONTH + @" {1,2}\d{1,2} \d{2}:\d{2}:\d{2} \d{4}) by \S{1,64}\s*$";

	// The weekday and the month of both forms of the IOS XR change comment.
	private const string IOS_XR_STAMP_DAY_AND_MONTH = @"(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|June?|July?|Aug(?:ust)?|Sep(?:tember)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)";

	/// <summary>The pattern of the rule <c>ios.nvram-last-updated</c>.</summary>
	internal const string NVRAM_LAST_UPDATED_PATTERN = @"(?i)^\s*!\s*NVRAM config last updated at\b.*$";

	/// <summary>The pattern of the rule <c>ios.ntp-clock-period</c>.</summary>
	internal const string NTP_CLOCK_PERIOD_PATTERN = @"(?i)^\s*ntp clock-period \d+\s*$";

	/// <summary>The pattern of the rule <c>iosxr.timestamp-line</c>.</summary>
	internal const string IOS_XR_TIMESTAMP_PATTERN = @"(?i)^\s*(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) +\d{1,2} \d{2}:\d{2}:\d{2}(?:\.\d+)? \S+\s*$";

	/// <summary>The pattern of the rule <c>nxos.command-header</c>.</summary>
	internal const string NX_OS_COMMAND_PATTERN = @"(?i)^\s*!Command:.*$";

	/// <summary>The pattern of the rule <c>nxos.time-header</c>.</summary>
	internal const string NX_OS_TIME_PATTERN = @"(?i)^\s*!Time:.*$";

	/// <summary>The pattern of the rule <c>nxos.running-configuration-last-done</c>.</summary>
	internal const string NX_OS_RUNNING_LAST_DONE_PATTERN = @"(?i)^\s*!Running configuration last done at:.*$";

	/// <summary>The pattern of the rule <c>nxos.startup-config-saved</c>.</summary>
	internal const string NX_OS_STARTUP_SAVED_PATTERN = @"(?i)^\s*!Startup config saved at:.*$";

	/// <summary>The pattern of the rule <c>asa.saved</c>.</summary>
	internal const string ASA_SAVED_PATTERN = @"(?i)^\s*: Saved\s*$";

	/// <summary>The pattern of the rule <c>asa.written-by</c>.</summary>
	internal const string ASA_WRITTEN_BY_PATTERN = @"(?i)^\s*: Written by\b.*$";

	/// <summary>The pattern of the rule <c>asa.cryptochecksum</c>.</summary>
	internal const string ASA_CRYPTOCHECKSUM_PATTERN = @"(?i)^\s*Cryptochecksum:[0-9a-f]+\s*$";

	/// <summary>Gets the config family of IOS, IOS XE and the IOS wireless controller.</summary>
	/// <value>The family named <see cref="IOS_FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId IosFamily { get; } = ConfigFamilyId.FromName(IOS_FAMILY_NAME);

	/// <summary>Gets the config family of IOS XR.</summary>
	/// <value>The family named <see cref="IOS_XR_FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId IosXrFamily { get; } = ConfigFamilyId.FromName(IOS_XR_FAMILY_NAME);

	/// <summary>Gets the config family of NX-OS.</summary>
	/// <value>The family named <see cref="NX_OS_FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId NxOsFamily { get; } = ConfigFamilyId.FromName(NX_OS_FAMILY_NAME);

	/// <summary>Gets the config family of the ASA and the FTD.</summary>
	/// <value>The family named <see cref="ASA_FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId AsaFamily { get; } = ConfigFamilyId.FromName(ASA_FAMILY_NAME);

	/// <summary>Gets the rules of the four families.</summary>
	/// <value>
	/// Sixteen rules, held by one static list so that every call adds the same objects: six of IOS, three of IOS XR, four of NX-OS and three of ASA; the rule that drops the progress message is one of the six and one of the three. Each is identified by its family and its pattern, whatever its evidence.
	/// </value>
	internal static IReadOnlyList<FamilyVolatileLineRule> Rules { get; } =
	[
		new(IosFamily, BUILDING_CONFIGURATION_PATTERN,
			"IOS and IOS XR print a progress message before the configuration text; it belongs to the show command, not to the configuration."),
		new(IosXrFamily, BUILDING_CONFIGURATION_PATTERN,
			"IOS and IOS XR print a progress message before the configuration text; it belongs to the show command, not to the configuration."),
		new(IosFamily, CURRENT_CONFIGURATION_BYTES_PATTERN,
			"IOS prints the size of the configuration in a header line; the figure changes with every edit and is not configuration content."),
		new(IosFamily, USING_BYTES_PATTERN,
			"IOS prints how much of the configuration memory is used on a status line; the figures change as memory fills or is compressed."),
		new(IosFamily, IOS_CHANGE_STAMP_PATTERN,
			"IOS and IOS XE print a comment near the top of the configuration with the time and, on some releases, the user of the last change, or a note that nothing changed since the last restart; the text differs between reads."),
		new(IosXrFamily, IOS_XR_CHANGE_STAMP_PATTERN,
			"IOS XR prints a comment, marked with two exclamation marks, near the top of the configuration with the time and user of the last change; the text differs between reads."),
		new(IosFamily, NVRAM_LAST_UPDATED_PATTERN,
			"IOS prints a comment with the time the stored configuration was last written; it changes on every save."),
		new(IosFamily, NTP_CLOCK_PERIOD_PATTERN,
			"IOS stores the NTP clock correction in the configuration; the value drifts as the clock is disciplined, so two reads differ."),
		new(IosXrFamily, IOS_XR_TIMESTAMP_PATTERN,
			"IOS XR prints the current date and time on a line before the output of a show command; the line is different on every read."),
		new(NxOsFamily, NX_OS_COMMAND_PATTERN,
			"NX-OS prints a header comment that repeats the command; the text depends on the options used to read the configuration."),
		new(NxOsFamily, NX_OS_TIME_PATTERN,
			"NX-OS prints the time of the read in a header comment; it differs on every read."),
		new(NxOsFamily, NX_OS_RUNNING_LAST_DONE_PATTERN,
			"NX-OS prints a comment with the time the running configuration was last changed; it moves with every edit."),
		new(NxOsFamily, NX_OS_STARTUP_SAVED_PATTERN,
			"NX-OS prints a comment with the time the startup configuration was last saved; it moves with every save."),
		new(AsaFamily, ASA_SAVED_PATTERN,
			"ASA prints a marker line after the command that is present only when the configuration is saved; it flips with unsaved edits."),
		new(AsaFamily, ASA_WRITTEN_BY_PATTERN,
			"ASA prints a comment with the user and time of the last write; it changes on every save. Pinned by repository tests; no vendor document was found."),
		new(AsaFamily, ASA_CRYPTOCHECKSUM_PATTERN,
			"ASA prints a checksum of the configuration near the end; it changes with every edit and with how the output was produced."),
	];

	/// <summary>Puts the rules of one family in force, and the switches of the names that belong to it; a switch or a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <param name="family">The family of the driver that is added: one of <see cref="IosFamily"/>, <see cref="IosXrFamily"/>, <see cref="NxOsFamily"/> and <see cref="AsaFamily"/>.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	/// <remarks>The IOS family has the two prefix switches and the ASA family has the switch of <see cref="FTD_DEVICE_TYPE"/>; the other two families have none.</remarks>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules, ConfigFamilyId family)
	{
		ArgumentNullException.ThrowIfNull(rules);

		if (family == IosFamily)
		{
			_ = rules.AddConfigFamilyPrefix(IOS_PREFIX, IosFamily).AddConfigFamilyPrefix(IOS_XE_PREFIX, IosFamily);
		}
		else if (family == AsaFamily)
		{
			_ = rules.AddConfigFamilyName(FTD_DEVICE_TYPE, AsaFamily);
		}

		foreach (FamilyVolatileLineRule rule in Rules.Where(rule => rule.Family == family))
		{
			_ = rules.AddFamilyVolatileLineRule(rule);
		}

		return rules;
	}

	/// <summary>Takes the rules of one family out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay. The switches stay too: the core has no verb that takes one out.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <param name="family">The family of the driver that is removed.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules, ConfigFamilyId family)
	{
		ArgumentNullException.ThrowIfNull(rules);

		foreach (FamilyVolatileLineRule rule in Rules.Where(rule => rule.Family == family))
		{
			_ = rules.RemoveFamilyVolatileLineRule(rule);
		}

		return rules;
	}
}
