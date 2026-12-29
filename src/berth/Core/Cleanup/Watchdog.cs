namespace GoldBull.Berth.Cleanup;

/// <summary>
/// Starts the script process that waits for the end of the test process and removes what carries a label.
/// </summary>
/// <remarks>
/// <c>wsl.exe</c> writes its errors to the standard output, so a script removes only what a list that succeeded names,
/// and only lines shaped like an id or a name.
/// The script is started by a launcher that ends at once, so that it is not in the process tree of the tests. The
/// scripts are constants: names, labels and paths reach them as arguments or environment variables, never as text of the
/// script.
/// </remarks>
internal static class Watchdog
{
	private const string SHELL_SCRIPT = """
		owner=$1; filter=label=$2; list=$3; shift 3
		set -f
		while kill -0 "$owner" 2>/dev/null; do
			case $(cat "/proc/$owner/status" 2>/dev/null) in *'State:	Z'*) break ;; esac
			sleep 1
		done
		IFS='
		'
		shaped() {
			for id in $1; do
				case ${id#sha256:} in '' | [!A-Za-z0-9]* | *[!A-Za-z0-9_.-]*) ;; *) printf '%s\n' "$id" ;; esac
			done
		}
		if ids=$("$@" "$list" --all --quiet --no-trunc --filter "$filter"); then for id in $(shaped "$ids"); do "$@" rm --force --volumes "$id"; done; fi
		if ids=$("$@" network ls --quiet --filter "$filter"); then for id in $(shaped "$ids"); do "$@" network rm "$id"; done; fi
		if ids=$("$@" volume ls --quiet --filter "$filter"); then for id in $(shaped "$ids"); do "$@" volume rm "$id"; done; fi
		if ids=$("$@" image ls --quiet --filter "$filter"); then for id in $(shaped "$ids"); do "$@" image rm --force "$id"; done; fi
		""";

	private const string SHELL_LAUNCHER = """
		if command -v setsid >/dev/null 2>&1; then detach=setsid; else detach=; fi
		$detach sh -c "$GB_BERTH_WATCHDOG" berth-watchdog "$@" </dev/null >/dev/null 2>&1 &
		""";

	private const string POWER_SHELL_SCRIPT = """
		$ErrorActionPreference = 'SilentlyContinue'
		$engine = @($env:GB_BERTH_ENGINE -split "`n")
		$file = $engine[0]
		$prefix = @($engine | Select-Object -Skip 1)
		$filter = "label=$($env:GB_BERTH_FILTER)"
		Wait-Process -Id ([int]$env:GB_BERTH_OWNER)
		function Select-Shaped($lines) {
			if ($LASTEXITCODE -eq 0) { $lines | Where-Object { $_ -cmatch '\A(sha256:)?[A-Za-z0-9][A-Za-z0-9_.-]*\z' } }
		}
		$ids = & $file @prefix $env:GB_BERTH_LIST --all --quiet --no-trunc --filter $filter
		foreach ($id in Select-Shaped $ids) { & $file @prefix rm --force --volumes $id }
		$ids = & $file @prefix network ls --quiet --filter $filter
		foreach ($id in Select-Shaped $ids) { & $file @prefix network rm $id }
		$ids = & $file @prefix volume ls --quiet --filter $filter
		foreach ($id in Select-Shaped $ids) { & $file @prefix volume rm $id }
		$ids = & $file @prefix image ls --quiet --filter $filter
		foreach ($id in Select-Shaped $ids) { & $file @prefix image rm --force $id }
		""";

	private const string POWER_SHELL_LAUNCHER = """
		Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -ArgumentList '-NoProfile', '-NonInteractive', '-EncodedCommand', $env:GB_BERTH_WATCHDOG
		""";

	/// <summary>
	/// Gets the command that starts a watchdog.
	/// </summary>
	/// <param name="engine">The engine to remove from.</param>
	/// <param name="label">The label, as <c>name=value</c>, of what is removed.</param>
	/// <param name="ownerProcessId">The process whose end the watchdog waits for.</param>
	/// <param name="isWindows">Whether the host is Windows.</param>
	/// <returns>The command of the launcher, which ends once the watchdog runs.</returns>
	public static CliCommand GetCommand(CleanupEngine engine, string label, int ownerProcessId, bool isWindows)
	{
		ArgumentNullException.ThrowIfNull(engine);
		ArgumentException.ThrowIfNullOrEmpty(label);

		string owner = ownerProcessId.ToString(CultureInfo.InvariantCulture);
		Dictionary<string, string> environment = new(engine.Environment, StringComparer.Ordinal);

		if (isWindows)
		{
			environment["GB_BERTH_WATCHDOG"] = Encode(POWER_SHELL_SCRIPT);
			environment["GB_BERTH_OWNER"] = owner;
			environment["GB_BERTH_FILTER"] = label;
			environment["GB_BERTH_LIST"] = engine.ContainerListVerb;
			environment["GB_BERTH_ENGINE"] = string.Join('\n', [engine.FileName, .. engine.Arguments]);

			return new CliCommand("powershell.exe", ["-NoProfile", "-NonInteractive", "-EncodedCommand", Encode(POWER_SHELL_LAUNCHER)]) { Environment = environment };
		}

		// A carriage return is part of a word to the shell.
		environment["GB_BERTH_WATCHDOG"] = SHELL_SCRIPT.ReplaceLineEndings("\n");

		return new CliCommand("sh", ["-c", SHELL_LAUNCHER.ReplaceLineEndings("\n"), "berth-launcher", owner, label, engine.ContainerListVerb, engine.FileName, .. engine.Arguments]) { Environment = environment };
	}

	/// <summary>
	/// Starts a watchdog for this process.
	/// </summary>
	/// <param name="runner">Runs the launcher.</param>
	/// <param name="engine">The engine to remove from.</param>
	/// <param name="label">The label, as <c>name=value</c>, of what is removed.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the launcher fails.</exception>
	public static async Task StartAsync(ICliRunner runner, CleanupEngine engine, string label, CancellationToken cancellationToken = default)
	{
		CliResult result = await runner.CaptureAsync(GetCommand(engine, label, Environment.ProcessId, OperatingSystem.IsWindows()), cancellationToken)
			.ConfigureAwait(false);

		if (result.ExitCode != 0)
		{
			throw new InvalidOperationException($"The watchdog did not start: the launcher ended with code {result.ExitCode}. {result.ErrorText.Trim()}");
		}
	}

	private static string Encode(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
}
