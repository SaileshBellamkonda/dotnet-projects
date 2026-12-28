#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;
using GoldBull.Berth.Runtimes.Wslc;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

/// <summary>
/// What the tests with Linux and Windows containers of one host share: the Windows service they call, and the report of
/// what they saw on both engines.
/// </summary>
internal sealed class CrossEngineFixture
{
	/// <summary>What the Windows service writes once it listens.</summary>
	public const string WindowsReady = "windows-service-ready";

	/// <summary>What the Windows service answers.</summary>
	public const string WindowsGreeting = "hello from windows";

	private const string ReportVariable = "BERTH_NETWORK_REPORT";

	// Answers every request on port 80 with the greeting.
	private const string Serve = $$"""
		$listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Any, 80)
		$listener.Start()
		Write-Output '{{WindowsReady}}'
		$body = '{{WindowsGreeting}}'
		$answer = [System.Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Length: $($body.Length)`r`nConnection: close`r`n`r`n$body")
		while ($true) {
			$client = $listener.AcceptTcpClient()
			try {
				$stream = $client.GetStream()
				$stream.ReadTimeout = 10000
				$null = $stream.Read((New-Object byte[] 4096), 0, 4096)
				$stream.Write($answer, 0, $answer.Length)
				$stream.Flush()
			} catch {
				Write-Output "request failed: $_"
			} finally {
				$client.Close()
			}
		}
		""";

	// What the host did for the stand-ins: the rule, the relays that listen and the addresses they could use.
	private const string HostState = """
		Get-NetFirewallRule -Name 'GoldBull.Berth-NAT-*' -ErrorAction SilentlyContinue | ForEach-Object {
			$_ | Format-List Name, Enabled, Direction, Action, Profile, PrimaryStatus
			$_ | Get-NetFirewallAddressFilter | Format-List LocalAddress, RemoteAddress
			$_ | Get-NetFirewallPortFilter | Format-List Protocol, LocalPort
		}
		Get-NetTCPConnection -State Listen | Where-Object { $_.LocalPort -ge 42800 -and $_.LocalPort -le 42899 } | Format-Table LocalAddress, LocalPort, OwningProcess
		Get-NetIPAddress -AddressFamily IPv4 | Format-Table InterfaceAlias, IPAddress, PrefixLength
		""";

	// Written as the test goes, so that a run that is killed leaves what it saw.
	private readonly string? _reportPath = Environment.GetEnvironmentVariable(ReportVariable);

	private readonly Stopwatch _elapsed = Stopwatch.StartNew();

	/// <summary>
	/// Gets the PowerShell script of the Windows service.
	/// </summary>
	/// <param name="atStart">What the service does before it listens.</param>
	/// <returns>The script.</returns>
	public static string WindowsService(string atStart = "") => $"$ErrorActionPreference = 'Stop'\n{atStart}\n{Serve}";

	/// <summary>
	/// Adds a line with the time since the test began to the report.
	/// </summary>
	/// <param name="line">The line.</param>
	public void Note(string line) => Report($"[{_elapsed.Elapsed:mm\\:ss}] {line}");

	/// <summary>
	/// Calls from a container until the answer is there. A stand-in that just started may not listen yet, so a call is
	/// repeated for a while.
	/// </summary>
	/// <param name="source">The container that calls.</param>
	/// <param name="direction">Who calls whom, for the report.</param>
	/// <param name="command">The command that calls.</param>
	/// <param name="expected">What the answer holds.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public async Task AssertReachesAsync(IContainer source, string direction, string[] command, string expected, CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();

		for (int attempt = 1; ; attempt++)
		{
			ExecResult result = await source.ExecAsync(command, cancellationToken).ConfigureAwait(true);

			if (result.ExitCode == 0 && result.Stdout.Contains(expected, StringComparison.Ordinal))
			{
				Note($"{direction}: answered at attempt {attempt}.");
				return;
			}

			Note($"{direction}: attempt {attempt} ended with code {result.ExitCode}. Output: {result.Stdout.Trim()} Error: {result.Stderr.Trim()}");
			Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(90), $"{direction} got no answer by name; see the report.");

			await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>
	/// Adds to the report what both engines hold of this session, and what the host did for it.
	/// </summary>
	/// <remarks>The stand-ins carry the session label, so they are among the containers of this session.</remarks>
	/// <param name="linux">The name of the Linux runtime.</param>
	/// <param name="networkName">The name of the network.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public async Task DescribeEnginesAsync(string linux, string networkName)
	{
		string label = $"label={ResourceReaper.ResourceReaperSessionLabel}={ResourceReaper.DefaultSessionId:D}";

		foreach (string name in (string[])[linux, WindowsRuntime.RuntimeName])
		{
			CleanupEngine engine = RuntimeProvider.Get(name).GetCleanupEngine()!;
			string[] list = [engine.ContainerListVerb, "--all", "--no-trunc", "--filter", label];

			_ = await DescribeAsync(name, engine, list).ConfigureAwait(true);
			// The library inspects the networks of wslc by type.
			string[] inspectNetwork = name == WslcRuntime.RuntimeName ? ["inspect", "--type", "network"] : ["network", "inspect"];
			_ = await DescribeAsync(name, engine, [.. inspectNetwork, networkName]).ConfigureAwait(true);

			string ids = await DescribeAsync(name, engine, [.. list, "--quiet"]).ConfigureAwait(true);

			foreach (string id in ids.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
				_ = await DescribeAsync(name, engine, ["inspect", "--type", "container", id]).ConfigureAwait(true);
				_ = await DescribeAsync(name, engine, ["logs", id]).ConfigureAwait(true);
			}
		}

		_ = await DescribeAsync("host", new CleanupEngine("powershell.exe", ["-NoProfile", "-NonInteractive", "-Command"]), [HostState]).ConfigureAwait(true);
	}

	/// <summary>
	/// Adds to the report what a command answers in a container. A failure is added instead of thrown.
	/// </summary>
	/// <param name="container">Gets the container.</param>
	/// <param name="command">The command.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public async Task DescribeContainerAsync(Func<IContainer> container, params string[] command)
	{
		Note($"In the container: {string.Join(' ', command)}");

#pragma warning disable CA1031 // Describing a failure must not replace it.
		try
		{
			using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));
			ExecResult result = await container().ExecAsync(command, limit.Token).ConfigureAwait(true);

			Report(result.Stdout + result.Stderr);
		}
		catch (Exception exception)
		{
			Report(exception.Message);
		}
#pragma warning restore CA1031
	}

	private async Task<string> DescribeAsync(string name, CleanupEngine engine, string[] arguments)
	{
		Note($"{name}: {engine.FileName} {string.Join(' ', arguments)}");

#pragma warning disable CA1031 // Describing a failure must not replace it.
		try
		{
			using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));

			CliResult result = await new CliRunner()
				.CaptureAsync(new CliCommand(engine.FileName, [.. engine.Arguments, .. arguments]) { Environment = engine.Environment }, limit.Token)
				.ConfigureAwait(true);

			Report(result.OutputText + result.ErrorText);
			return result.ExitCode == 0 ? result.OutputText : string.Empty;
		}
		catch (Exception exception)
		{
			Report(exception.Message);
			return string.Empty;
		}
#pragma warning restore CA1031
	}

	private void Report(string text)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(text);

		if (_reportPath is { Length: > 0 })
		{
			File.AppendAllText(_reportPath, text + Environment.NewLine);
		}
	}
}
