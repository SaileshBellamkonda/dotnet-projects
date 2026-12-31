namespace GoldBull.ContainerRuntimes.Wsl;

/// <summary>
/// Stands in for <c>wsl.exe</c> with one distribution whose state the commands change.
/// </summary>
internal sealed class FakeWsl : ICliRunner
{
	private readonly Lock _lock = new();

	private readonly TaskCompletionSource<int> _daemon = new();

	public bool Registered { get; set; }

	public bool Ready { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the root file system brings Docker.
	/// </summary>
	public bool RootfsHasDocker { get; set; }

	public bool DaemonRuns { get; set; }

	public bool DaemonFails { get; set; }

	public int? MarkerExitCode { get; set; }

	/// <summary>
	/// Gets or sets the answer of <c>wslinfo</c>; <see langword="null"/> where there is no such program.
	/// </summary>
	public string? NetworkingMode { get; set; } = "nat";

	/// <summary>
	/// Gets or sets the answer of <c>ip route get</c>.
	/// </summary>
	public string Route { get; set; } = string.Empty;

	public List<string> Commands { get; } = [];

	public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
	{
		List<string> arguments = [.. command.Arguments];
		int exec = arguments.IndexOf("--exec");
		string line = string.Join(' ', exec < 0 ? arguments : arguments.Skip(exec + 1));
		string output = string.Empty;
		int exitCode = 0;

		if (command.FileName != "wsl.exe" || command.Environment?["WSL_UTF8"] != "1")
		{
			throw new InvalidOperationException("Not a wsl.exe command with UTF-8 output.");
		}

		if (line == "/bin/sleep infinity")
		{
			lock (_lock)
			{
				Commands.Add(line);
			}

			return await _daemon.Task.ConfigureAwait(false);
		}

		if (line.Contains("exec dockerd", StringComparison.Ordinal))
		{
			lock (_lock)
			{
				Commands.Add(line);
				DaemonRuns = !DaemonFails;
			}

			return DaemonFails ? 1 : await _daemon.Task.ConfigureAwait(false);
		}

		// Gives another caller the chance to come in between, as a real process does. The held commands above are
		// recorded without it: nobody awaits them, so the order of the record would otherwise be left to timing.
		await Task.Delay(10, cancellationToken)
			.ConfigureAwait(false);

		lock (_lock)
		{
			Commands.Add(line);

			if (line == "--list --quiet")
			{
				output = Registered ? "Ubuntu\r\nberth-test\r\n" : "Ubuntu\r\n";
			}
			else if (arguments[0] == "--import")
			{
				exitCode = Registered ? -1 : 0;
				Registered = true;
			}
			else if (arguments[0] == "--unregister")
			{
				Registered = false;
			}
			else if (line.StartsWith("/usr/bin/test ", StringComparison.Ordinal))
			{
				exitCode = MarkerExitCode ?? (Ready ? 0 : 1);
			}
			else if (line.StartsWith("/bin/touch ", StringComparison.Ordinal))
			{
				Ready = true;
			}
			else if (line.Contains(" which ", StringComparison.Ordinal))
			{
				exitCode = RootfsHasDocker ? 0 : 1;
			}
			else if (line.EndsWith(" docker version", StringComparison.Ordinal))
			{
				exitCode = DaemonRuns ? 0 : 1;
			}
			else if (line.EndsWith(" wslinfo --networking-mode", StringComparison.Ordinal))
			{
				exitCode = NetworkingMode is null ? 127 : 0;
				output = NetworkingMode + "\n";
			}
			else if (line.EndsWith(" ip -4 route get 1.1.1.1", StringComparison.Ordinal))
			{
				output = Route + "\n";
			}
			else if (line.StartsWith("/usr/bin/tail ", StringComparison.Ordinal))
			{
				output = "failed to start daemon\n";
			}
		}

		await standardOutput.WriteAsync(Encoding.UTF8.GetBytes(output), cancellationToken)
			.ConfigureAwait(false);

		return exitCode;
	}
}
