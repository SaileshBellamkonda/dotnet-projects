#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Wslc;

using Xunit;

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

		Assert.Equal(plain.Environment!["BERTH_WATCHDOG"], command.Environment!["BERTH_WATCHDOG"]);

		if (isWindows)
		{
			Assert.Equal(plain.Arguments, command.Arguments);
			Assert.Equal(Hostile, command.Environment["BERTH_FILTER"]);
		}
		else
		{
			Assert.Equal(plain.Arguments[1], command.Arguments[1]);
			Assert.Equal(2, command.Arguments.Count(static argument => argument == Hostile));
			Assert.DoesNotContain('\r', command.Environment["BERTH_WATCHDOG"]);
		}
	}

	/// <summary>
	/// The watchdog waits for its owner and then removes, by label, containers, networks, volumes and images.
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

			// Prints one id for each list, and writes down what it was asked.
			await File.WriteAllTextAsync(
				program,
				isWindows
					? "Add-Content -Path $env:FAKE_LOG -Value ($args -join ' ')\nif ($args -contains '--quiet') { 'x' }\n"
					: "printf '%s\\n' \"$*\" >> \"$FAKE_LOG\"\ncase \"$*\" in *--quiet*) echo x ;; esac\n",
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
				"network rm x",
				"volume ls --quiet --filter label=a=b c",
				"volume rm x",
				"image ls --quiet --filter label=a=b c",
				"image rm --force x",
			];

			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
			timeout.CancelAfter(TimeSpan.FromMinutes(1));

			while (!File.Exists(log) || (await File.ReadAllLinesAsync(log, timeout.Token)).Length < expected.Length)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
			}

			Assert.Equal(expected, await File.ReadAllLinesAsync(log, token));
		}
		finally
		{
			folder.Delete(recursive: true);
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
					string owner = container.Owner is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $",\"{ResourceReaper.SessionOwnerLabel}\":\"{container.Owner}\"");
					return $"{{\"Id\":\"{container.Id}\",\"Name\":\"/{container.Id}\",\"Config\":{{\"Labels\":{{\"{ResourceReaper.ResourceReaperSessionLabel}\":\"{container.Session}\"{owner}}}}}}}";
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
