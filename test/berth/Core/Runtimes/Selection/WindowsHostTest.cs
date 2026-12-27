#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Images;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;
using GoldBull.Berth.Runtimes.Wsl;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Testing;
using GoldBull.Berth.Volumes;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Selection;

/// <summary>
/// Runs the library on a Windows host that has <c>wslc</c> and WSL, without <c>BERTH_RUNTIME</c>: the choice of the
/// runtime, the move of a privileged container to <c>wsl</c> and the removal of what a killed test process left.
/// </summary>
/// <remarks>
/// Explicit, because it makes real resources and removes what ended sessions left. The Berth workflow runs it.
/// </remarks>
public sealed class WindowsHostTest
{
	private const string ReadyVariable = "BERTH_HOST_READY";

	private const string ReportVariable = "BERTH_HOST_REPORT";

	private static readonly string[] Kinds = ["containers", "networks", "volumes", "images"];

	private readonly List<string> _report = [];

	/// <summary>
	/// The process that gets killed: it makes resources on both engines and then waits.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public async Task LeaveResourcesRunning()
	{
		string? ready = Environment.GetEnvironmentVariable(ReadyVariable);
		Assert.SkipWhen(ready is null, "Only the host test starts this test, in a process that it then kills.");

		CancellationToken token = TestContext.Current.CancellationToken;
		DirectoryInfo context = Directory.CreateTempSubdirectory("berth-host-");
		await File.WriteAllTextAsync(Path.Combine(context.FullName, "Dockerfile"), $"FROM {CommonImages.Alpine.FullName}\n", token).ConfigureAwait(true);

		await using INetwork network = new NetworkBuilder().Build();
		await using IVolume volume = new VolumeBuilder().Build();
		await using IVolume routedVolume = new VolumeBuilder().Build();
		await using IFutureDockerImage image = new ImageFromDockerfileBuilder().WithDockerfileDirectory(context.FullName).Build();

		await using IContainer plain = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.WithVolumeMount(volume, "/data")
			.Build();

		await using IContainer privileged = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithNetwork(network)
			.WithVolumeMount(routedVolume, "/data")
			.WithPrivileged(true)
			.Build();

		await image.CreateAsync(token).ConfigureAwait(true);
		await plain.StartAsync(token).ConfigureAwait(true);
		await privileged.StartAsync(token).ConfigureAwait(true);

		await File.WriteAllLinesAsync(ready + ".part", [ResourceReaper.DefaultSessionId.ToString("D"), plain.Id, privileged.Id], token).ConfigureAwait(true);
		File.Move(ready + ".part", ready!);

		await Task.Delay(TimeSpan.FromMinutes(10), token).ConfigureAwait(true);
	}

	/// <summary>
	/// Without <c>BERTH_RUNTIME</c> a container runs on <c>wslc</c> and a privileged one on <c>wsl</c>. When the whole
	/// process tree is killed, the watchdog removes what the process made on both engines, and the next start removes
	/// what an ended session left without a watchdog.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public async Task ChoosesRoutesAndCleansUpAfterAKill()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The host under test is Windows.");

		CancellationToken token = TestContext.Current.CancellationToken;

		try
		{
			Assert.Null(Environment.GetEnvironmentVariable(RuntimeRegistry.OverrideVariable));
			Assert.Equal(WslcRuntime.RuntimeName, RuntimeProvider.ResolveName(null));

			// Asked here for its failure, which the answer below does not give; both come from one probe.
			Exception? windows = RuntimeProvider.GetUnavailableReason(WindowsRuntime.RuntimeName);
			Assert.True(windows is null, $"The windows runtime is not available: {windows}");
			Assert.True(RuntimeProvider.SupportsWindowsContainers);

			await KillAndVerifyAsync(token).ConfigureAwait(true);
		}
		finally
		{
			foreach (string line in _report)
			{
				TestContext.Current.TestOutputHelper?.WriteLine(line);
			}

			if (Environment.GetEnvironmentVariable(ReportVariable) is { Length: > 0 } path)
			{
				await File.WriteAllLinesAsync(path, _report, CancellationToken.None).ConfigureAwait(true);
			}
		}
	}

	private async Task KillAndVerifyAsync(CancellationToken token)
	{
		CleanupEngine wslc = RuntimeProvider.Get(WslcRuntime.RuntimeName).GetCleanupEngine()!;
		CleanupEngine wsl = RuntimeProvider.Get(WslRuntime.RuntimeName).GetCleanupEngine()!;
		DirectoryInfo folder = Directory.CreateTempSubdirectory("berth-host-");
		string ready = Path.Combine(folder.FullName, "ready");
		ConcurrentQueue<string> output = new();
		string left = $"{ResourceReaper.ResourceReaperSessionLabel}={Guid.NewGuid():D}";
		string session;

		using (Process child = StartChild(ready, output))
		{
			try
			{
				long started = Stopwatch.GetTimestamp();

				while (!File.Exists(ready) && !child.HasExited && Stopwatch.GetElapsedTime(started) < TimeSpan.FromMinutes(8))
				{
					await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(true);
				}

				_report.Add("Output of the process to be killed:");
				_report.AddRange(output);
				Assert.True(File.Exists(ready), "The process to be killed did not make its resources; see its output.");

				string[] facts = await File.ReadAllLinesAsync(ready, token).ConfigureAwait(true);
				session = $"{ResourceReaper.ResourceReaperSessionLabel}={facts[0]}";

				await AssertRoutedAsync(wslc, wsl, session, facts[1], facts[2], string.Join('\n', output), token).ConfigureAwait(true);
				await LeaveWithoutWatchdogAsync(wslc, left, token).ConfigureAwait(true);
				await LeaveWithoutWatchdogAsync(wsl, left, token).ConfigureAwait(true);
			}
			finally
			{
				child.Kill(entireProcessTree: true);
			}

			// Not WaitForExitAsync, which also waits for the output: a program outside the tree may still hold it.
			long ending = Stopwatch.GetTimestamp();

			while (!child.HasExited && Stopwatch.GetElapsedTime(ending) < TimeSpan.FromSeconds(30))
			{
				await Task.Delay(TimeSpan.FromMilliseconds(200), token).ConfigureAwait(true);
			}

			Assert.True(child.HasExited, "The killed process did not end.");
		}

		// The watchdogs alone: this process has made nothing on either engine yet.
		long killed = Stopwatch.GetTimestamp();
		string afterKill;

		do
		{
			await Task.Delay(TimeSpan.FromSeconds(5), token).ConfigureAwait(true);
			afterKill = await DescribeAsync(wslc, wsl, session, token).ConfigureAwait(true);
		}
		while (afterKill != Nothing && Stopwatch.GetElapsedTime(killed) < TimeSpan.FromMinutes(3));

		_report.Add($"{Stopwatch.GetElapsedTime(killed).TotalSeconds:0} s after the kill: {afterKill}");

		// The next start: the first resource on an engine sweeps what ended sessions left there.
		IContainer plain = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.Build();

		IContainer privileged = new ContainerBuilder(CommonImages.Alpine)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.WithPrivileged(true)
			.Build();

		await using ConfiguredAsyncDisposable plainDisposal = plain.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable privilegedDisposal = privileged.ConfigureAwait(true);

		await plain.StartAsync(token).ConfigureAwait(true);
		await privileged.StartAsync(token).ConfigureAwait(true);

		string planted = await DescribeAsync(wslc, wsl, left, token).ConfigureAwait(true);
		string afterStart = await DescribeAsync(wslc, wsl, session, token).ConfigureAwait(true);
		_report.Add($"Left without a watchdog, after the next start: {planted}");
		_report.Add($"The killed session, after the next start: {afterStart}");

		Assert.Multiple(
			() => Assert.Equal(Nothing, afterKill),
			() => Assert.Equal(Nothing, planted),
			() => Assert.Equal(Nothing, afterStart));
	}

	private static string Nothing { get; } = Describe(WslcRuntime.RuntimeName, [0, 0, 0, 0]) + "; " + Describe(WslRuntime.RuntimeName, [0, 0, 0, 0]);

	private static string Describe(string engine, IEnumerable<int> counts)
		=> $"{engine}: " + string.Join(", ", Kinds.Zip(counts, static (kind, count) => count < 0 ? $"{kind} unknown" : $"{kind} {count}"));

	private static async Task<string> DescribeAsync(CleanupEngine wslc, CleanupEngine wsl, string label, CancellationToken cancellationToken)
		=> Describe(WslcRuntime.RuntimeName, await CountAsync(wslc, label, cancellationToken).ConfigureAwait(true))
			+ "; "
			+ Describe(WslRuntime.RuntimeName, await CountAsync(wsl, label, cancellationToken).ConfigureAwait(true));

	// -1 where the engine gives no answer, which must not look like nothing left.
	private static async Task<int[]> CountAsync(CleanupEngine engine, string label, CancellationToken cancellationToken)
	{
		int[] counts = new int[Kinds.Length];

		for (int index = 0; index < Kinds.Length; index++)
		{
			string[] list = Kinds[index] switch
			{
				"containers" => [engine.ContainerListVerb, "--all", "--quiet", "--no-trunc"],
				"networks" => ["network", "ls", "--quiet"],
				"volumes" => ["volume", "ls", "--quiet"],
				_ => ["image", "ls", "--quiet"],
			};

			CliResult result = await RunAsync(engine, [.. list, "--filter", $"label={label}"], cancellationToken).ConfigureAwait(true);
			counts[index] = result.ExitCode == 0 ? Lines(result).Length : -1;
		}

		return counts;
	}

	private async Task AssertRoutedAsync(CleanupEngine wslc, CleanupEngine wsl, string session, string plain, string privileged, string output, CancellationToken cancellationToken)
	{
		int[] onWslc = await CountAsync(wslc, session, cancellationToken).ConfigureAwait(true);
		int[] onWsl = await CountAsync(wsl, session, cancellationToken).ConfigureAwait(true);
		_report.Add($"Before the kill: {Describe(WslcRuntime.RuntimeName, onWslc)}; {Describe(WslRuntime.RuntimeName, onWsl)}");

		Assert.Contains("Linux containers run on the wslc runtime: it is the first choice on this host", output, StringComparison.Ordinal);
		Assert.Contains("The container needs HostConfig.Privileged, which wslc cannot do", output, StringComparison.Ordinal);

		// An empty list proves nothing unless the same question found the resources before.
		Assert.All(onWslc, static count => Assert.True(count > 0));
		Assert.All(onWsl.Take(3), static count => Assert.True(count > 0));

		string[] listWslc = Lines(await RunAsync(wslc, [wslc.ContainerListVerb, "--all", "--quiet", "--no-trunc"], cancellationToken).ConfigureAwait(true));
		Assert.Contains(plain, listWslc);
		Assert.DoesNotContain(privileged, listWslc);

		CliResult inspected = await RunAsync(wsl, ["inspect", "--format", "{{.HostConfig.Privileged}}", privileged], cancellationToken).ConfigureAwait(true);
		Assert.Equal("true", inspected.OutputText.Trim());
	}

	// A container, a network and a volume of an ended process, which no watchdog waits for.
	private static async Task LeaveWithoutWatchdogAsync(CleanupEngine engine, string session, CancellationToken cancellationToken)
	{
		string[] labels = ["--label", $"{ResourceReaper.SessionOwnerLabel}={SessionOwner.Machine};{int.MaxValue};1", "--label", session];
		string name = $"berth-left-{Guid.NewGuid():N}";

		string[][] commands =
		[
			["create", .. labels, CommonImages.Alpine.FullName],
			["network", "create", .. labels, name],
			["volume", "create", .. labels, name],
		];

		foreach (string[] command in commands)
		{
			CliResult result = await RunAsync(engine, command, cancellationToken).ConfigureAwait(true);
			Assert.True(result.ExitCode == 0, $"{engine.FileName} {string.Join(' ', command)}: {result.ErrorText}");
		}
	}

	private static Task<CliResult> RunAsync(CleanupEngine engine, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
		=> new CliRunner().CaptureAsync(new CliCommand(engine.FileName, [.. engine.Arguments, .. arguments]) { Environment = engine.Environment }, cancellationToken);

	private static string[] Lines(CliResult result)
		=> result.OutputText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	private static Process StartChild(string ready, ConcurrentQueue<string> output)
	{
		string host = Environment.ProcessPath!;
		List<string> arguments = Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
			? [typeof(WindowsHostTest).Assembly.Location]
			: [];

		arguments.AddRange(["--filter-method", $"{typeof(WindowsHostTest).FullName}.{nameof(LeaveResourcesRunning)}", "--explicit", "only"]);

		ProcessStartInfo start = new(host, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
		start.Environment[ReadyVariable] = ready;

		Process process = new() { StartInfo = start };

		void Keep(object sender, DataReceivedEventArgs data)
		{
			if (data.Data is { } line)
			{
				output.Enqueue(line);
			}
		}

		process.OutputDataReceived += Keep;
		process.ErrorDataReceived += Keep;
		process.Start();
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();

		return process;
	}
}
