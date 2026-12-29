namespace GoldBull.Berth.Tests.Cleanup;

/// <summary>
/// Covers the sweep of ended sessions with a stand-in for the engine, and the watchdog script with a stand-in engine
/// program, so that nothing of a real engine is touched.
/// </summary>
public sealed class CleanupTest
{
	/// <summary>
	/// This process is not gone, nor is a process of another machine; an ended process is, also when its id is in use.
	/// </summary>
	[Fact]
	public void OwnerIsGoneOnlyWhenItsProcessEnded()
	{
		string[] current = SessionOwner.Current.Split(';');

		Assert.False(SessionOwner.IsGone(SessionOwner.Current));
		Assert.False(SessionOwner.IsGone($"elsewhere/windows;{int.MaxValue};1"));
		Assert.False(SessionOwner.IsGone("not an owner"));
		Assert.True(SessionOwner.IsGone($"{current[0]};{int.MaxValue};{current[2]}"));
		Assert.True(SessionOwner.IsGone($"{current[0]};{current[1]};1"));
	}

	/// <summary>
	/// An owner of the same WSL distribution that is older than the distribution ran before its last restart. A younger
	/// one may run in another process namespace, and another distribution or machine cannot be told.
	/// </summary>
	/// <param name="machine">The machine of the owner.</param>
	/// <param name="secondsAfterStart">When the owner started, from the start of the distribution.</param>
	/// <param name="gone">Whether the owner counts as ended.</param>
	[Theory]
	[InlineData("host/wsl:ubuntu/pid:[1]", -60, true)]
	[InlineData("host/wsl:ubuntu/pid:[1]", 60, false)]
	[InlineData("host/wsl:debian/pid:[1]", -60, false)]
	[InlineData("elsewhere/wsl:ubuntu/pid:[1]", -60, false)]
	[InlineData("host/pid:[1]", -60, false)]
	public void OwnerFromBeforeARestartOfTheDistributionIsGone(string machine, int secondsAfterStart, bool gone)
	{
		DateTime start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
		string owner = $"{machine};1;{start.AddSeconds(secondsAfterStart).Ticks}";

		Assert.Equal(gone, SessionOwner.IsGone(owner, "host/wsl:ubuntu/pid:[2]", start));
		Assert.False(SessionOwner.IsGone(owner, "host/wsl:ubuntu/pid:[2]", null));
	}

	/// <summary>
	/// Turned off cleanup is reported for the first resource only.
	/// </summary>
	[Fact]
	public void TurnedOffCleanupIsReportedOnce()
	{
		FakeLogger logger = new();
		int reported = 0;

		SessionCleanup.ReportDisabled(logger, ref reported);
		SessionCleanup.ReportDisabled(logger, ref reported);

		Assert.Equal(LogLevel.Warning, Assert.Single(logger.Collector.GetSnapshot()).Level);
	}

	/// <summary>
	/// Only what has the owner label of an ended process and a session id is removed.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task SweepRemovesOnlyWhatEndedSessionsLeft()
	{
		string session = Guid.NewGuid().ToString("D");
		ListingRunner runner = new(
			("gone", session, "ended"),
			("running", session, "alive"),
			("kept", Guid.Empty.ToString("D"), "ended"),
			("unowned", session, null));

		await SessionSweep.SweepAsync(new WslcRuntime(runner), static owner => owner == "ended", TestContext.Current.CancellationToken);

		Assert.Equal(["rm --force --volumes gone"], runner.Removals);
	}

	/// <summary>
	/// The watchdog is started before the sweep, and each has a limit of its own: a sweep with much to remove, on a slow
	/// engine, leaves the session with its watchdog, and a watchdog that does not start leaves the sweep its time.
	/// </summary>
	/// <param name="stalls">The step that runs until its limit ends it.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("sweep")]
	[InlineData("watchdog")]
	public async Task AStepThatRunsOutOfTimeDoesNotTakeTheOtherWithIt(string stalls)
	{
		ConcurrentQueue<string> started = new();
		StepRunner engine = new("sweep", stalls, started);
		StepRunner launcher = new("watchdog", stalls, started);

		await SessionCleanup.PrepareAsync(new WslcRuntime(engine), new CleanupEngine("engine", []), "a=b", launcher, TimeSpan.FromSeconds(2), NullLogger.Instance)
			.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

		Assert.Equal(["watchdog", "sweep"], started.Distinct(StringComparer.Ordinal));
	}

	/// <summary>
	/// The launcher gets every name as an argument or a variable, and the scripts are the same whatever the names are.
	/// </summary>
	/// <param name="isWindows">Whether the command is the one of Windows.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void NamesAreNeverPartOfAScript(bool isWindows)
	{
		const string Hostile = "a=$(touch x);'\"";
		CleanupEngine engine = new("engine", ["--name", Hostile]);

		CliCommand command = Watchdog.GetCommand(engine, Hostile, 1, isWindows);
		CliCommand plain = Watchdog.GetCommand(new CleanupEngine("engine", []), "a=b", 1, isWindows);

		Assert.Equal(plain.Environment!["GB_BERTH_WATCHDOG"], command.Environment!["GB_BERTH_WATCHDOG"]);

		if (isWindows)
		{
			Assert.Equal(plain.Arguments, command.Arguments);
			Assert.Equal(Hostile, command.Environment["GB_BERTH_FILTER"]);
		}
		else
		{
			Assert.Equal(plain.Arguments[1], command.Arguments[1]);
			Assert.Equal(2, command.Arguments.Count(static argument => argument == Hostile));
			Assert.DoesNotContain('\r', command.Environment["GB_BERTH_WATCHDOG"]);
		}
	}

	/// <summary>
	/// The watchdog waits for its owner and then removes, by label, containers, networks, volumes and images: nothing of
	/// a list that failed, and no line that is not shaped like an id or a name.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task WatchdogRemovesAfterItsOwnerEnded()
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		bool isWindows = OperatingSystem.IsWindows();
		DirectoryInfo folder = Directory.CreateTempSubdirectory("berth-watchdog-");

		try
		{
			string log = Path.Combine(folder.FullName, "log");
			string program = Path.Combine(folder.FullName, isWindows ? "engine.ps1" : "engine.sh");

			// Writes down what it was asked. Lists an id beside lines that are none, and fails one list after printing a name.
			await File.WriteAllTextAsync(
				program,
				isWindows
					? "[IO.File]::AppendAllText($env:FAKE_LOG, ($args -join ' ') + \"`n\")\n"
						+ "switch (\"$($args[0]) $($args[1])\") { 'ps --all' { 'x'; 'Error: cannot reach db'; '-f' } 'network ls' { 'partial'; exit 1 } 'volume ls' { 'v_1.a-b' } 'image ls' { 'sha256:0a1b' } }\n"
					: "printf '%s\\n' \"$*\" >> \"$FAKE_LOG\"\n"
						+ "case \"$1 $2\" in 'ps --all') printf '%s\\n' x 'Error: cannot reach db' -f ;; 'network ls') echo partial; exit 1 ;; 'volume ls') echo v_1.a-b ;; 'image ls') echo sha256:0a1b ;; esac\n",
				token);

			CleanupEngine engine = isWindows
				? new("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", program])
				: new("sh", [program]);

			engine = engine with { Environment = new Dictionary<string, string> { ["FAKE_LOG"] = log } };

			using Process owner = Process.Start(isWindows
				? new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", "Start-Sleep 300"])
				: new ProcessStartInfo("sleep", ["300"]))!;

			try
			{
				CliResult launched = await new CliRunner().CaptureAsync(Watchdog.GetCommand(engine, "a=b c", owner.Id, isWindows), token);
				Assert.Equal(0, launched.ExitCode);

				await Task.Delay(TimeSpan.FromSeconds(2), token);
				Assert.False(File.Exists(log));
			}
			finally
			{
				owner.Kill();
				await owner.WaitForExitAsync(token);
			}

			string[] expected =
			[
				"ps --all --quiet --no-trunc --filter label=a=b c",
				"rm --force --volumes x",
				"network ls --quiet --filter label=a=b c",
				"volume ls --quiet --filter label=a=b c",
				"volume rm v_1.a-b",
				"image ls --quiet --filter label=a=b c",
				"image rm --force sha256:0a1b",
			];

			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
			timeout.CancelAfter(TimeSpan.FromMinutes(1));

			string written = string.Empty;

			while (written.Count(static character => character == '\n') < expected.Length)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
				written = File.Exists(log) ? await ReadSharedAsync(log, timeout.Token) : string.Empty;
			}

			Assert.Equal(expected, written.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	// The stand-in engine still appends: on Windows its append fails against a reader that does not share for writing.
	private static async Task<string> ReadSharedAsync(string path, CancellationToken cancellationToken)
	{
		FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using StreamReader reader = new(stream);
		return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
	}

	// Notes its step when it is asked to run a command, and as the stalling step only ends with the token. Like a runner of
	// processes, it starts nothing when the token is cancelled already.
	private sealed class StepRunner(string step, string stalls, ConcurrentQueue<string> started) : ICliRunner
	{
		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			started.Enqueue(step);

			if (step == stalls)
			{
				await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			}

			return 0;
		}
	}

	// Answers as wslc does for containers, and has no networks, volumes or images.
	private sealed class ListingRunner(params (string Id, string Session, string? Owner)[] containers) : ICliRunner
	{
		public List<string> Removals { get; } = [];

		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			string output = string.Empty;

			if (command.Arguments[0] == "list")
			{
				output = string.Join('\n', containers.Select(static container => container.Id));
			}
			else if (command.Arguments[0] == "inspect")
			{
				output = "[" + string.Join(',', containers.Where(container => command.Arguments.Contains(container.Id)).Select(static container =>
				{
					string owner = container.Owner is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $",\"{ResourceCleanup.SESSION_OWNER_LABEL}\":\"{container.Owner}\"");
					return $"{{\"Id\":\"{container.Id}\",\"Name\":\"/{container.Id}\",\"Config\":{{\"Labels\":{{\"{ResourceCleanup.CLEANUP_SESSION_LABEL}\":\"{container.Session}\"{owner}}}}}}}";
				})) + "]";
			}
			else if (command.Arguments[0] == "rm")
			{
				Removals.Add(string.Join(' ', command.Arguments));
			}

			await standardOutput.WriteAsync(Encoding.UTF8.GetBytes(output), cancellationToken).ConfigureAwait(false);
			return 0;
		}
	}
}
