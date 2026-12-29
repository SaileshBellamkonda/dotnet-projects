#nullable enable

using System;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Networking;
using GoldBull.Berth.Networks;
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
	private readonly CrossEngineFixture _fixture = new();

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

	/// <summary>
	/// Containers on <c>wslc</c> and on <c>wsl</c>, one of them moved there by the library, reach each other by their names.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact(Explicit = true)]
	public async Task WslcAndWslContainersReachEachOtherByName()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Both engines are those of a Windows host.");

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromMinutes(14));
		CancellationToken token = limit.Token;

		string networkName = "berth-cross-" + Guid.NewGuid().ToString("N");

		INetwork network = new NetworkBuilder()
			.WithRuntime(WslcRuntime.RuntimeName)
			.WithName(networkName)
			.Build();

		IContainer wslcService = new ContainerBuilder(CommonImages.HelloWorld)
			.WithRuntime(WslcRuntime.RuntimeName)
			.WithNetwork(network)
			.WithNetworkAliases("wslc-service")
			.WithPortBinding(8080, true)
			.Build();

		IContainer wslcClient = new ContainerBuilder(CommonImages.Alpine)
			.WithRuntime(WslcRuntime.RuntimeName)
			.WithNetwork(network)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.Build();

		// Privileged, so that the library moves it to wsl.
		IContainer wslService = new ContainerBuilder(CommonImages.HelloWorld)
			.WithRuntime(WslcRuntime.RuntimeName)
			.WithPrivileged(true)
			.WithNetwork(network)
			.WithNetworkAliases("wsl-service")
			.WithPortBinding(8080, true)
			.Build();

		IContainer wslClient = new ContainerBuilder(CommonImages.Alpine)
			.WithRuntime(WslRuntime.RuntimeName)
			.WithNetwork(network)
			.WithEntrypoint(CommonCommands.SleepInfinity)
			.Build();

		await using ConfiguredAsyncDisposable networkDisposal = network.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable wslcServiceDisposal = wslcService.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable wslcClientDisposal = wslcClient.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable wslServiceDisposal = wslService.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable wslClientDisposal = wslClient.ConfigureAwait(true);

		try
		{
			await wslcService.StartAsync(token).ConfigureAwait(true);
			await wslcClient.StartAsync(token).ConfigureAwait(true);
			await wslClient.StartAsync(token).ConfigureAwait(true);
			await wslService.StartAsync(token).ConfigureAwait(true);
			_fixture.Note("All containers run, and the stand-ins were started.");

			await _fixture.AssertReachesAsync(wslcClient, "wslc -> wsl", ["wget", "-q", "-O", "-", "-T", "20", "http://wsl-service:8080/ping"], "PONG", token).ConfigureAwait(true);
			await _fixture.AssertReachesAsync(wslClient, "wsl -> wslc", ["wget", "-q", "-O", "-", "-T", "20", "http://wslc-service:8080/ping"], "PONG", token).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_fixture.Note($"Failed: {exception}");
			await _fixture.DescribeContainerAsync(() => wslcClient, "sh", "-c", "cat /etc/resolv.conf /etc/hosts; nslookup wsl-service; getent hosts host.wslc.internal").ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => wslClient, "sh", "-c", "cat /etc/resolv.conf /etc/hosts; nslookup wslc-service").ConfigureAwait(true);

			throw;
		}
	}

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
			.WithCommand(Convert.ToBase64String(Encoding.Unicode.GetBytes(CrossEngineFixture.WindowsService())))
			.WithWaitStrategy(Wait.ForWindowsContainer().UntilMessageIsLogged(CrossEngineFixture.WindowsReady))
			.Build();

		// Disposed in the reverse order: the containers leave the network before it is deleted.
		await using ConfiguredAsyncDisposable networkDisposal = network.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable linuxServiceDisposal = linuxService.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable linuxClientDisposal = linuxClient.ConfigureAwait(true);
		await using ConfiguredAsyncDisposable windowsServiceDisposal = windowsService.ConfigureAwait(true);

		try
		{
			await linuxService.StartAsync(token).ConfigureAwait(true);
			_fixture.Note($"The Linux service runs on {linux}.");

			await linuxClient.StartAsync(token).ConfigureAwait(true);
			_fixture.Note($"The Linux client runs on {linux}.");

			// The Windows member gives both engines their stand-ins.
			await windowsService.StartAsync(token).ConfigureAwait(true);
			_fixture.Note("The Windows service runs, and the stand-ins were started.");

			await _fixture.AssertReachesAsync(windowsService, "Windows -> Linux", ["curl.exe", "--silent", "--show-error", "--max-time", "20", "http://linux-service:8080/ping"], "PONG", token).ConfigureAwait(true);
			await _fixture.AssertReachesAsync(linuxClient, "Linux -> Windows", ["wget", "-q", "-O", "-", "-T", "20", "http://windows-service:80/"], CrossEngineFixture.WindowsGreeting, token).ConfigureAwait(true);

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_fixture.Note($"Failed: {exception}");

			await _fixture.DescribeEnginesAsync(linux, networkName).ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => windowsService, "cmd", "/c", "ipconfig /all & nslookup linux-service").ConfigureAwait(true);
			await _fixture.DescribeContainerAsync(() => linuxClient, "sh", "-c", "cat /etc/resolv.conf /etc/hosts; nslookup windows-service; getent hosts host.wslc.internal").ConfigureAwait(true);

			throw;
		}
	}
}
