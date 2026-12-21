// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port.BuiltIn;

/// <summary>
/// The frozen port-state vectors of the built-in platforms: what the file <c>PortStateGolden.txt</c> holds, how it is read, and how the answer of the reader is rendered to the same lines.
/// </summary>
/// <remarks>
/// <para>
/// The file is the artefact. It is a readable text, one block per device type key, with a tab for each level of indentation and a tab between the kind of a line and its value (a value is kept as it is, to the
/// end of the line). A block <c>profile</c> lists the flags, the name pattern, the excluded device types and the text of every pattern list of the profile, then, for each of five interface names, the rendered
/// status, diagnostic, shutdown and no-shutdown commands. A line <c>no-profile</c> names a key that has no profile. Lines that start with <c>#</c> and blank lines are comments.
/// </para>
/// <para>
/// The generator, <see cref="Write"/>, rewrites the file from what the reader answers now. It runs only when the environment variable <see cref="UPDATE_VARIABLE"/> is set to <c>1</c> (see
/// <c>PortStateGoldenTests</c>); a change to a profile that the file does not hold fails the comparison, and the file is regenerated, and reviewed, on purpose.
/// </para>
/// </remarks>
internal static class PortStateGolden
{
	/// <summary>The name of the file, and of the resource it is embedded as.</summary>
	internal const string FILE_NAME = "PortStateGolden.txt";

	/// <summary>The environment variable that lets the generator rewrite the file.</summary>
	internal const string UPDATE_VARIABLE = "NETTILLER_UPDATE_PORT_GOLDEN";

	private const char TAB = '\t';

	private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<string>>> _blocks = new(ReadBlocks);

	/// <summary>Gets the interface names the commands are rendered for: Cisco, Junos, Linux, SR Linux and Nexus style.</summary>
	/// <value>The five names.</value>
	internal static IReadOnlyList<string> InterfaceNames { get; } = ["GigabitEthernet0/1", "ge-0/0/1", "eth1", "ethernet-1/1", "Eth1/1"];

	/// <summary>Gets the 20 device type keys that have a profile, in the order of the file.</summary>
	/// <value>The keys.</value>
	internal static IReadOnlyList<string> ProfileKeys { get; } =
	[
		"cisco_ios", "cisco_xe", "cisco_nxos", "cisco_xr", "cisco_asa", "arista_eos", "juniper", "juniper_junos", "paloalto_panos", "fortinet",
		"huawei", "huawei_vrp", "huawei_vrpv8", "vyos", "vyatta_vyos", "brocade_vyos", "linux", "frr", "nokia_srl", "mikrotik_routeros",
	];

	/// <summary>Gets the device type keys that must have no profile: the generic platform and its terminal-server aliases, and the wireless controller that shares the descriptor of Cisco IOS.</summary>
	/// <value>The keys.</value>
	internal static IReadOnlyList<string> KeysWithoutProfile { get; } = ["generic", "generic_termserver", "terminal_server", "cisco_ioswlc", "endpoint_only"];

	/// <summary>Gets the blocks of the file, each under its first line (<c>profile</c> or <c>no-profile</c>, a tab and the key).</summary>
	/// <value>The lines of each block, the first line included, without comments and blank lines.</value>
	internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Blocks => _blocks.Value;

	/// <summary>Gets the first line of the block of a key that has a profile.</summary>
	/// <param name="key">The device type key.</param>
	/// <returns>The line.</returns>
	internal static string ProfileHeader(string key) => "profile" + TAB + key;

	/// <summary>Gets the line that names a key that has no profile.</summary>
	/// <param name="key">The device type key.</param>
	/// <returns>The line.</returns>
	internal static string NoProfileLine(string key) => "no-profile" + TAB + key;

	/// <summary>Renders the block of a key from the answer of the reader.</summary>
	/// <param name="key">The device type key.</param>
	/// <param name="resolved">The profile the reader answers for the key, with the flags it derived.</param>
	/// <returns>The lines of the block, the first line included.</returns>
	internal static IReadOnlyList<string> RenderProfile(string key, ResolvedPortStateProfile resolved)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(resolved);

		PortStateProfile profile = resolved.Profile;
		List<string> lines =
		[
			ProfileHeader(key),
			Line(1, "commit-after", Flag(resolved.CommitAfter)),
			Line(1, "shared-candidate", Flag(resolved.SharedCandidate)),
			Line(1, "requires-explicit-allow", Flag(profile.RequiresExplicitAllow)),
			Line(1, "supports-remediation", Flag(profile.SupportsRemediation)),
			Line(1, "empty-reply-is-not-found", Flag(profile.EmptyReplyIsNotFound)),
		];

		if (profile.NamePattern is not null)
		{
			lines.Add(Line(1, "name-pattern", profile.NamePattern));
		}

		AddAll(lines, "except", profile.ExceptDeviceTypes);
		AddAll(lines, "admin-down", profile.AdminDownPatterns);
		AddAll(lines, "oper-up", profile.OperUpPatterns);
		AddAll(lines, "oper-down", profile.OperDownPatterns);
		AddAll(lines, "err-disabled", profile.ErrDisabledPatterns);
		AddAll(lines, "not-found", profile.NotFoundPatterns);
		AddAll(lines, "management", profile.ManagementInterfacePatterns);

		foreach (string name in InterfaceNames)
		{
			lines.Add(Line(1, "interface", name));
			lines.Add(Line(2, "status", PortStateProfile.Render(profile.StatusCommand, name)));
			lines.AddRange(profile.DiagnosticCommands.Select(template => Line(2, "diagnostic", PortStateProfile.Render(template, name))));
			lines.AddRange(profile.ShutdownCommands.Select(template => Line(2, "shutdown", PortStateProfile.Render(template, name))));
			lines.AddRange(profile.NoShutdownCommands.Select(template => Line(2, "no-shutdown", PortStateProfile.Render(template, name))));
		}

		return lines;
	}

	/// <summary>Renders the whole file from the profiles the registry answers now.</summary>
	/// <param name="registry">The registry whose profiles are rendered.</param>
	/// <returns>The text of the file, with CRLF line ends, ending with a line end.</returns>
	/// <exception cref="InvalidOperationException">A key of <see cref="ProfileKeys"/> has no profile, or a key of <see cref="KeysWithoutProfile"/> has one.</exception>
	internal static string RenderFile(DeviceDriverRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(registry);

		List<string> lines =
		[
			"# The frozen port-state vectors of the built-in platforms: what each device type key of the default registry answers for the port-down flow.",
			"# Compared with the answer of the reader by PortStateGoldenTests (NetTiller.Profiles.Tests); it does not follow the code, the code follows it. Change a line only with the profile it freezes.",
			"# Layout: a block per key, indented with tabs; a tab separates the kind of a line from its value, which is kept as it is to the end of the line.",
			"# Commands are rendered for five interface names (Cisco, Junos, Linux, SR Linux and Nexus style); every pattern list is the text of its patterns, in order.",
			"# Rewritten from the answer of the reader by the test Regenerate_WithTheOptInSet_RewritesTheGoldenFromTheReader, which runs only when " + UPDATE_VARIABLE + "=1.",
			string.Empty,
		];

		foreach (string key in ProfileKeys)
		{
			ResolvedPortStateProfile resolved = registry.GetPortStateProfile(key) ?? throw new InvalidOperationException($"The key '{key}' has no port-state profile in the registry.");
			lines.AddRange(RenderProfile(key, resolved));
			lines.Add(string.Empty);
		}

		foreach (string key in KeysWithoutProfile)
		{
			if (registry.GetPortStateProfile(key) is not null)
			{
				throw new InvalidOperationException($"The key '{key}' has a port-state profile in the registry, but it must have none.");
			}

			lines.Add(NoProfileLine(key));
		}

		return string.Join("\r\n", lines) + "\r\n";
	}

	/// <summary>Rewrites the file in the source folder of these tests from the profiles the registry answers now.</summary>
	/// <param name="registry">The registry whose profiles are written.</param>
	internal static void Write(DeviceDriverRegistry registry)
	{
		ArgumentNullException.ThrowIfNull(registry);

		string directory = SourceTree.FromAssemblyMetadata(typeof(PortStateGolden).Assembly, "NetTillerProfilesTestsDirectory");
		File.WriteAllText(Path.Combine(directory, "Port", FILE_NAME), RenderFile(registry), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	private static string Flag(bool value) => value ? "true" : "false";

	private static string Line(int depth, string kind, string value)
	{
		if (value.Contains('\r', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"The value of a '{kind}' line holds a line break, which the file cannot carry.");
		}

		return new string(TAB, depth) + kind + TAB + value;
	}

	private static void AddAll(List<string> lines, string kind, IReadOnlyList<string> values) => lines.AddRange(values.Select(value => Line(1, kind, value)));

	private static Dictionary<string, IReadOnlyList<string>> ReadBlocks()
	{
		using Stream stream = typeof(PortStateGolden).Assembly.GetManifestResourceStream(FILE_NAME)
			?? throw new InvalidOperationException($"The resource '{FILE_NAME}' is not embedded in the test assembly.");
		using StreamReader reader = new(stream, Encoding.UTF8);

		Dictionary<string, IReadOnlyList<string>> blocks = new(StringComparer.Ordinal);
		List<string>? current = null;
		string? line;
		while ((line = reader.ReadLine()) is not null)
		{
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}

			if (line[0] != TAB)
			{
				current = [line];
				blocks.Add(line, current);
			}
			else
			{
				(current ?? throw new InvalidOperationException("An indented line comes before the first block of the golden file.")).Add(line);
			}
		}

		return blocks;
	}
}
