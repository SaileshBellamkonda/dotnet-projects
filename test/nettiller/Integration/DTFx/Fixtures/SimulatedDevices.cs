// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Stateful simulated devices for the orchestration tests: the transcript simulators of <c>NetTiller.Core.Tests</c>, wrapped so that what one SSH connection
/// changes is what the next connection reads (see <see cref="ConfigStore"/>). The simulators themselves are used unmodified; the wrapper only refreshes the
/// canned show output before each line and copies the simulator's applied lines to the store after it.
/// </summary>
/// <remarks>
/// Devices here print no credential of the worker and no secret of their own, so a configuration read back from them (a push verification, a read-back after an unconfirmed
/// commit) may legitimately appear in the history; the redaction tests use their own device with secrets in its configuration.
/// </remarks>
internal static class SimulatedDevices
{
	/// <summary>The path of the file the simulated Linux host keeps its configuration in.</summary>
	public const string LINUX_CONFIG_PATH = "/etc/app.conf";

	/// <summary>The command that reads the readiness probe of the simulated Linux host: it prints <c>pending</c> until <see cref="ConfigStore.PendingReadinessReads"/> reads have been made, then <c>ready</c>.</summary>
	public const string LINUX_READINESS_COMMAND = "cat /etc/app.ready";

	private const string LINUX_CONFIG_COMMAND = "cat " + LINUX_CONFIG_PATH;

	private static readonly Regex _echoAppend = new(@"^echo '(?<text>[^']*)' >> /etc/app\.conf$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	private static readonly Regex _sedDelete = new(@"^sed -i '/(?<text>[^/]*)/d' /etc/app\.conf$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	private static readonly IReadOnlyList<ScriptChunk> _silence = [];

	/// <summary>The device types <see cref="CommitModel"/> can play.</summary>
	public static readonly IReadOnlyList<string> CommitModelTypes = ["juniper_junos", "cisco_xr", "vyos", "nokia_srl"];

	/// <summary>
	/// The commit-model device types whose driver answers quickly. The <c>vyos</c> driver settles the channel after the prompt (a session still costs more than the three below), so the tests that would open a dozen sessions use these three and leave <c>vyos</c> to one dedicated test.
	/// </summary>
	public static readonly IReadOnlyList<string> FastCommitModelTypes = ["juniper_junos", "cisco_xr", "nokia_srl"];

	/// <summary>
	/// Creates a Linux host with one configuration file (<see cref="LINUX_CONFIG_PATH"/>): <c>cat</c> prints it, <c>echo 'x' >> file</c> appends a line and
	/// <c>sed -i '/x/d' file</c> deletes the lines containing <c>x</c>. A readiness probe (<see cref="LINUX_READINESS_COMMAND"/>) answers <c>pending</c> for the first
	/// <see cref="ConfigStore.PendingReadinessReads"/> reads and <c>ready</c> after them. Everything else (login, <c>sudo -s</c>, <c>exit</c>, unknown commands) is the unmodified
	/// <c>LinuxShellScript</c>.
	/// </summary>
	/// <param name="store">The state shared by every connection.</param>
	/// <returns>The factory of the device of one shell.</returns>
	public static Func<ScriptedDevice> Linux(ConfigStore store)
	{
		ArgumentNullException.ThrowIfNull(store);

		return () =>
		{
			LinuxShellScript script = new(ScriptedCredentials.USER, "linux01", ScriptedCredentials.SECRET);
			return new ScriptedDevice(
				time =>
				{
					ScriptedDeviceTransport transport = script.Attach(time);
					Wrap(transport, (data, inner) => RespondLinux(script, store, data, inner));
					return transport;
				},
				() => store.Lines,
				() => store.Lines,
				() => [],
				() => 0,
				() => script.LoggedOut,
				script.Outputs,
				rejected: null);
		};
	}

	/// <summary>
	/// Creates a Cisco IOS device whose <c>show running-config</c> prints a configuration with secrets and with lines that change on every read (a change time, a size), plus
	/// the lines that were applied so far. It exists for the backup and redaction tests.
	/// </summary>
	/// <param name="store">The state shared by every connection.</param>
	/// <param name="extraShowOutputs">Further canned outputs.</param>
	/// <param name="bulkOutputs">Commands whose output is a given number of lines, delivered in small pieces (see <see cref="Bulk"/>).</param>
	/// <returns>The factory of the device of one shell.</returns>
	public static Func<ScriptedDevice> Ios(ConfigStore store, IReadOnlyDictionary<string, string[]>? extraShowOutputs = null, IReadOnlyDictionary<string, int>? bulkOutputs = null)
	{
		ArgumentNullException.ThrowIfNull(store);

		return () =>
		{
			CiscoIosScript script = new("router", ScriptedCredentials.SECRET, startPrivileged: false);
			script.ShowOutputs["show version"] = ["Cisco IOS Software, Version 15.2(4)M", "router uptime is 1 week"];
			foreach (KeyValuePair<string, string[]> extra in extraShowOutputs ?? new Dictionary<string, string[]>())
			{
				script.ShowOutputs[extra.Key] = extra.Value;
			}

			foreach (string line in store.Rejected)
			{
				_ = script.RejectedConfig.Add(line);
			}

			int synced = 0;
			return new ScriptedDevice(
				time =>
				{
					ScriptedDeviceTransport transport = script.Attach(time);
					Wrap(transport, (data, inner) =>
					{
						if (bulkOutputs is not null && bulkOutputs.TryGetValue(data.TrimEnd('\r', '\n'), out int lines))
						{
							return Bulk(data.TrimEnd('\r', '\n'), lines, script.Prompt);
						}

						script.ShowOutputs["show running-config"] = IosConfiguration(store);
						IReadOnlyList<ScriptChunk>? reply = inner(data);
						while (synced < script.AppliedConfig.Count)
						{
							store.Apply(script.AppliedConfig[synced++]);
						}

						return reply;
					});
					return transport;
				},
				() => script.AppliedConfig,
				() => store.Lines,
				() => [],
				() => script.SaveCount,
				() => script.LoggedOut,
				script.ShowOutputs,
				script.RejectedConfig);
		};
	}

	/// <summary>
	/// Creates a device of a commit-model platform (<c>juniper_junos</c>, <c>cisco_xr</c>, <c>vyos</c> or <c>nokia_srl</c>): lines typed in configuration mode are only a candidate, a
	/// <c>commit</c> activates them (into <paramref name="store"/>), and the configuration the device prints is its base plus what was committed. The store's
	/// <see cref="ConfigStore.Fault"/> makes a commit fail to answer, executed or not.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="store">The state shared by every connection.</param>
	/// <returns>The factory of the device of one shell.</returns>
	public static Func<ScriptedDevice> CommitModel(string deviceType, ConfigStore store)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(store);

		return deviceType switch
		{
			"juniper_junos" => () => Commit(new JunosScript("junos1", ScriptedCredentials.USER), store, "show configuration", JunosBase, static script => script.Candidate, static script => script.Running, static script => script.Commits, static script => script.RejectedConfig, static script => script.ShowOutputs, static (script, time) => script.Attach(time), static script => script.LoggedOut),
			"cisco_xr" => () => Commit(new XrScript("router"), store, "show running-config", XrBase, static script => script.Candidate, static script => script.Running, static script => script.Commits, static script => script.RejectedConfig, static script => script.ShowOutputs, static (script, time) => script.Attach(time), static script => script.LoggedOut),
			"vyos" => () => Commit(new VyosScript("vyos", ScriptedCredentials.USER), store, "show configuration", VyosBase, static script => script.Candidate, static script => script.Running, static script => script.Commits, static script => script.RejectedConfig, static script => script.ShowOutputs, static (script, time) => script.Attach(time), static script => script.LoggedOut),
			"nokia_srl" => () => Commit(new NokiaSrlScript("n1", ScriptedCredentials.USER), store, "info from running /", NokiaSrlBase, static script => script.Candidate, static script => script.Running, static script => script.Commits, static script => script.RejectedConfig, static script => script.ShowOutputs, static (script, time) => script.Attach(time), static script => script.LoggedOut),
			_ => throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-model device type of the simulator."),
		};
	}

	/// <summary>Gets the command that prints the configuration of a commit-model device type.</summary>
	/// <param name="deviceType">The platform.</param>
	/// <returns>The command.</returns>
	public static string ConfigCommand(string deviceType) => deviceType switch
	{
		"cisco_xr" => "show running-config",
		"nokia_srl" => "info from running /",
		_ => "show configuration",
	};

	/// <summary>Gets configuration lines to push to a commit-model device type, with a text that identifies them in a read-back.</summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="token">A unique text the lines carry (for example a description), so a read-back can tell this change from another.</param>
	/// <returns>The lines, typed in configuration mode.</returns>
	public static IReadOnlyList<string> ChangeLines(string deviceType, string token) => deviceType switch
	{
		"juniper_junos" => [$"set interfaces ge-0/0/0 description {token}"],
		"cisco_xr" => ["interface GigabitEthernet0/0/0/0", $"description {token}"],
		"vyos" => [$"set interfaces ethernet eth0 description {token}"],
		"nokia_srl" => [$"set / system information location \"{token}\""],
		_ => throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-model device type of the simulator."),
	};

	/// <summary>
	/// Builds the answer to a command that prints a long output (about 75 characters a line). The output is delivered in pieces of 100 lines, each a fixed fake millisecond
	/// after the previous, because the shared scripted server sends whatever is readable in one SSH data packet and FxSsh refuses a packet of tens of kilobytes (60 KB failed with an ArgumentOutOfRangeException in the pump, 15 KB worked).
	/// </summary>
	/// <param name="command">The command, as typed.</param>
	/// <param name="lines">The number of output lines.</param>
	/// <param name="prompt">The prompt printed after the output.</param>
	/// <returns>The chunks of the answer.</returns>
	public static IReadOnlyList<ScriptChunk> Bulk(string command, int lines, string prompt)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(prompt);

		const int PIECE = 100;
		List<ScriptChunk> chunks = [new ScriptChunk(command + "\r\n")];
		for (int start = 0; start < lines; start += PIECE)
		{
			StringBuilder piece = new();
			for (int index = start; index < Math.Min(start + PIECE, lines); index++)
			{
				_ = piece.Append(CultureInfo.InvariantCulture, $"line {index:D4} of a very long device output with some padding to make it bigger\r\n");
			}

			chunks.Add(new ScriptChunk(piece.ToString(), TimeSpan.FromMilliseconds((start / PIECE) + 1)));
		}

		chunks.Add(new ScriptChunk(prompt, TimeSpan.FromMilliseconds((lines / PIECE) + 2)));
		return chunks;
	}

	private static void Wrap(ScriptedDeviceTransport transport, Func<string, Func<string, IReadOnlyList<ScriptChunk>?>, IReadOnlyList<ScriptChunk>?> around)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder ?? (static _ => null);
		transport.Responder = data => around(data, inner);
	}

	private static IReadOnlyList<ScriptChunk>? RespondLinux(LinuxShellScript script, ConfigStore store, string data, Func<string, IReadOnlyList<ScriptChunk>?> inner)
	{
		string line = data.TrimEnd('\r', '\n');
		if (string.Equals(line, LINUX_CONFIG_COMMAND, StringComparison.Ordinal))
		{
			return Reply(line, LinuxConfiguration(store), script.Prompt);
		}

		if (string.Equals(line, LINUX_READINESS_COMMAND, StringComparison.Ordinal))
		{
			return Reply(line, [store.ReadReadiness() ? "ready" : "pending"], script.Prompt);
		}

		Match append = _echoAppend.Match(line);
		if (append.Success)
		{
			if (!store.IgnoreWrites)
			{
				store.Apply(append.Groups["text"].Value);
			}

			return Reply(line, [], script.Prompt);
		}

		Match delete = _sedDelete.Match(line);
		if (delete.Success)
		{
			store.RemoveContaining(delete.Groups["text"].Value);
			return Reply(line, [], script.Prompt);
		}

		return inner(data);
	}

	private static IReadOnlyList<ScriptChunk> Reply(string echo, IEnumerable<string> output, string prompt) =>
		[new ScriptChunk(echo + "\r\n" + string.Concat(output.Select(static text => text + "\r\n")) + prompt)];

	private static string[] LinuxConfiguration(ConfigStore store) => ["# managed by the NetTiller integration tests", .. store.Lines];

	private static string[] IosConfiguration(ConfigStore store)
	{
		// The change time and the size differ on every read, like a real device's: the hash of the normalized text must not.
		int read = store.NextRead();
		return
		[
			"Building configuration...",
			string.Create(CultureInfo.InvariantCulture, $"Current configuration : {1000 + read} bytes"),
			string.Create(CultureInfo.InvariantCulture, $"! Last configuration change at 10:{read % 60:D2}:00 UTC Sat Sep 26 2026 by admin"),
			"hostname router",
			"enable secret 5 $1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1",
			"username admin password 0 hunter2pass",
			"snmp-server community S3cretComm RO",
			.. store.Lines,
			"end",
		];
	}

	private static string[] JunosBase(ConfigStore store) => ["version 21.4R3-S2.3;", "system {", "    host-name junos1;", "}", .. store.Lines];

	private static string[] XrBase(ConfigStore store) => ["hostname router", .. store.Lines, "end"];

	private static string[] VyosBase(ConfigStore store) => ["system {", "    host-name vyos", "}", .. store.Lines];

	private static string[] NokiaSrlBase(ConfigStore store) => ["system {", "    name {", "        host-name n1", "    }", "}", .. store.Lines];

	private static ScriptedDevice Commit<TScript>(
		TScript script,
		ConfigStore store,
		string configCommand,
		Func<ConfigStore, string[]> render,
		Func<TScript, IReadOnlyList<string>> candidate,
		Func<TScript, IReadOnlyList<string>> running,
		Func<TScript, IReadOnlyList<string>> commits,
		Func<TScript, HashSet<string>> rejected,
		Func<TScript, Dictionary<string, string[]>> showOutputs,
		Func<TScript, ManualTimeProvider, ScriptedDeviceTransport> attach,
		Func<TScript, bool> loggedOut)
	{
		foreach (string line in store.Rejected)
		{
			_ = rejected(script).Add(line);
		}

		int syncedLines = 0;
		int syncedCommits = 0;

		void Sync()
		{
			IReadOnlyList<string> active = running(script);
			while (syncedLines < active.Count)
			{
				store.Apply(active[syncedLines++]);
			}

			IReadOnlyList<string> done = commits(script);
			while (syncedCommits < done.Count)
			{
				store.RecordCommit(done[syncedCommits++]);
			}
		}

		return new ScriptedDevice(
			time =>
			{
				ScriptedDeviceTransport transport = attach(script, time);
				Wrap(transport, (data, inner) =>
				{
					showOutputs(script)[configCommand] = render(store);
					string line = data.TrimEnd('\r', '\n');
					bool isCommit = line.StartsWith("commit", StringComparison.Ordinal);
					CommitFault fault = isCommit ? store.Fault : CommitFault.None;
					if (fault == CommitFault.NeverExecuted)
					{
						return _silence;
					}

					IReadOnlyList<ScriptChunk>? reply = inner(data);
					Sync();
					return fault == CommitFault.ExecutedButSilent ? _silence : reply;
				});
				return transport;
			},
			() => [.. candidate(script), .. running(script)],
			() => store.Lines,
			() => store.Commits,
			() => 0,
			() => loggedOut(script),
			showOutputs(script),
			rejected(script));
	}
}
