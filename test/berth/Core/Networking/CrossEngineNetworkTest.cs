#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Cleanup;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Networking;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;
using GoldBull.Berth.Runtimes.Wsl;
using GoldBull.Berth.Runtimes.Wslc;
using GoldBull.Berth.Testing;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

/// <summary>
/// Puts Linux containers and a Windows container of one host on one network and lets them call each other by name,
/// through the stand-ins, the relay and the firewall rule that the library makes.
/// </summary>
/// <remarks>
/// Explicit, because it needs a Windows host with both engines and adds a firewall rule. The Berth workflow runs it.
/// </remarks>
public sealed class CrossEngineNetworkTest
{
	private const string ReportVariable = "BERTH_NETWORK_REPORT";

	private const string WindowsReady = "windows-service-ready";

	private const string WindowsGreeting = "hello from windows";

	// Answers every request on port 80 with the greeting.
	private const string WindowsService = $$"""
		$ErrorActionPreference = 'Stop'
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
	/// A Linux service on <c>wslc</c> and a Windows service reach each other by their names.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public Task WslcAndWindowsContainersReachEachOtherByName() => ReachEachOtherAsync(WslcRuntime.RuntimeName);

	/// <summary>
	/// A Linux service on <c>wsl</c> and a Windows service reach each other by their names.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public Task WslAndWindowsContainersReachEachOtherByName() => ReachEachOtherAsync(WslRuntime.RuntimeName);

	private async Task ReachEachOtherAsync(string linux)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Both engines are those of a Windows host.");

		// Ends the test while it can still tell what it saw.
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(14));
		CancellationToken token = limit.Token;

		string networkName = "berth-cross-" + Guid.NewGuid().ToString("N");

		// The image of the Windows stand-in, so that the run pulls only one Windows image.
		string windowsImage = StandInCommands.WindowsImage(WindowsHostImage.TagFor(Environment.OSVersion.Version));

		INetwork network = new NetworkBuilder()
			.WithRuntime(linux)
			.WithName(networkName)
			.Build();

		IContainer linuxService = new ContainerBuilder(CommonImages.HelloWorld)
			.WithRuntime(linux)
			.WithNetwork(network)
			.WithNetworkAliases("linux-service")
			.WithPortBinding(8080, true)
			.Build();

		IContainer linuxClient = new ContainerBuilder(CommonImages.Alpine)
			.WithRuntime(linux)
			.WithNetwork(network)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.Build();

		IContainer windowsService = new ContainerBuilder(windowsImage)
			.WithRuntime(WindowsRuntime.RuntimeName)
			.WithNetwork(network)
			.WithNetworkAliases("windows-service")
			.WithPortBinding(80, true)
			.WithEntrypoint("powershell.exe", "-NoProfile", "-NonInteractive", "-EncodedCommand")
			.WithCommand(Convert.ToBase64String(Encoding.Unicode.GetBytes(WindowsService)))
			.WithWaitStrategy(Wait.ForWindowsContainer().UntilMessageIsLogged(WindowsReady))
			.Build();

		// Disposed in the reverse order: the containers leave the network before it is deleted.
		await using ConfiguredAsyncDisposable networkDisposal = network.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable linuxServiceDisposal = linuxService.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable linuxClientDisposal = linuxClient.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable windowsServiceDisposal = windowsService.ConfigureAwait(true);

		try
		{
			await linuxService.StartAsync(token).ConfigureAwait(true);
			Note($"The Linux service runs on {linux}.");

			await linuxClient.StartAsync(token).ConfigureAwait(true);
			Note($"The Linux client runs on {linux}.");

			// The Windows member gives both engines their stand-ins.
			await windowsService.StartAsync(token).ConfigureAwait(true);
			Note("The Windows service runs, and the stand-ins were started.");

			await AssertReachesAsync(windowsService, "Windows -> Linux", ["curl.exe", "--silent", "--show-error", "--max-time", "20", "http://linux-service:8080/ping"], "PONG", token).ConfigureAwait(true);
			await AssertReachesAsync(linuxClient, "Linux -> Windows", ["wget", "-q", "-O", "-", "-T", "20", "http://windows-service:80/"], WindowsGreeting, token).ConfigureAwait(true);

			await DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			Note($"Failed: {exception}");

			await DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
			await DescribeContainerAsync(windowsService, "cmd", "/c", "ipconfig /all & nslookup linux-service").ConfigureAwait(true);
			await DescribeContainerAsync(linuxClient, "sh", "-c", "cat /etc/resolv.conf /etc/hosts; nslookup windows-service; getent hosts host.wslc.internal").ConfigureAwait(true);

			throw;
		}
	}

	private void Note(string line) => Report($"[{_elapsed.Elapsed:mm\\:ss}] {line}");

	private void Report(string text)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(text);

		if (_reportPath is { Length: > 0 })
		{
			File.AppendAllText(_reportPath, text + Environment.NewLine);
		}
	}

	// A stand-in that just started may not listen yet, so a call is repeated for a while.
	private async Task AssertReachesAsync(IContainer source, string direction, string[] command, string expected, CancellationToken cancellationToken)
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

	// The stand-ins carry the session label, so they are among the containers of this session.
	private async Task DescribeEnginesAsync(string linux, string networkName)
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

	private async Task DescribeContainerAsync(IContainer container, params string[] command)
	{
		Note($"In the container: {string.Join(' ', command)}");

#pragma warning disable CA1031 // Describing a failure must not replace it.
		try
		{
			using CancellationTokenSource limit = new(TimeSpan.FromMinutes(1));
			ExecResult result = await container.ExecAsync(command, limit.Token).ConfigureAwait(true);

			Report(result.Stdout + result.Stderr);
		}
		catch (Exception exception)
		{
			Report(exception.Message);
		}
#pragma warning restore CA1031
	}
}
