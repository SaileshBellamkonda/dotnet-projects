#nullable enable

using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;

using GoldBull.Berth.Networking;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Tests.Runtimes.Docker;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Berth.Tests.Networking;

public sealed class HostRouteTest
{
	private readonly FakeCliRunner _powershell = new(FakeCliRunner.Success(string.Empty));

	private readonly List<(IPAddress Address, IPEndPoint Target)> _relays = [];

	private readonly List<(int Port, string Password, IReadOnlyList<(ushort Listen, ushort Target)> Forwards)> _tunnels = [];

	private readonly HostRoute _route;

	private int? _prefixLength;

	private string? _wslcHostName = "host.wslc.internal";

	public HostRouteTest()
	{
		_route = new HostRoute(
			NullLogger.Instance,
			new WindowsFirewall(_powershell),
			static () => IPAddress.Parse("10.1.0.4"),
			_ => _prefixLength,
			(address, target) =>
			{
				_relays.Add((address, target));
				return (WindowsFirewall.FirstPort + _relays.Count - 1, new Relay());
			},
			static () => "ltsc2025",
			static () => null,
			() => _wslcHostName,
			(port, password, forwards, _) =>
			{
				_tunnels.Add((port, password, forwards));
				return Task.FromResult<IAsyncDisposable>(new Relay());
			});
	}

	[Theory]
	[InlineData("windows", "wslc", true)]
	[InlineData("windows", "wsl", true)]
	[InlineData("wslc", "windows", true)]
	[InlineData("wsl", "windows", true)]
	[InlineData("wslc", "wsl", true)]
	[InlineData("wsl", "wslc", true)]
	[InlineData("wslc", "wslc", false)]
	[InlineData("docker", "wsl", false)]
	[InlineData("nerdctl", "wslc", false)]
	[InlineData("windows", "windows", false)]
	[InlineData("docker", "windows", false)]
	public void OnlyTheEnginesOfThisMachineWithARouteAreConnected(string service, string engine, bool connected)
		=> Assert.Equal(connected, _route.Connects(new FakeEngine(service), new FakeEngine(engine)));

	[Fact]
	public void ARemoteWindowsEngineIsNotConnected()
	{
		FakeEngine remote = new("windows") { EngineEndpoint = new Uri("tcp://build.invalid:2376") };

		Assert.False(_route.Connects(remote, new FakeEngine("wsl")));
	}

	[Theory]
	[InlineData("wslc", "socat -t 600 TCP-LISTEN:80,fork,reuseaddr TCP:host.wslc.internal:50080 & wait")]
	[InlineData("wsl", "socat -t 600 TCP-LISTEN:80,fork,reuseaddr TCP:10.1.0.4:50080 & wait")]
	public async Task ALinuxStandInForwardsToTheWindowsService(string engine, string script)
	{
		FakeEngine linux = new(engine);

		StandIn standIn = await _route.CreateStandInAsync(Service(new FakeEngine("windows")), linux, "net", TestContext.Current.CancellationToken);

		Assert.Equal(StandInCommands.LinuxImage, standIn.Parameters.Image);
		Assert.Equal([script], standIn.Parameters.Cmd);
		Assert.Equal([StandInCommands.LinuxImage], linux.Pulled);
		Assert.Empty(_powershell.Commands);
		Assert.Empty(_relays);
	}

	[Fact]
	public async Task AWslcStandInUsesTheHostNameOfTheWslcSettings()
	{
		_wslcHostName = "host.containers.internal";

		StandIn standIn = await _route.CreateStandInAsync(Service(new FakeEngine("windows")), new FakeEngine("wslc"), "net", TestContext.Current.CancellationToken);

		Assert.Equal(["socat -t 600 TCP-LISTEN:80,fork,reuseaddr TCP:host.containers.internal:50080 & wait"], standIn.Parameters.Cmd);
	}

	[Fact]
	public async Task WithoutAHostNameAWslcContainerCannotReachAWindowsService()
	{
		FakeEngine wslc = new("wslc");
		_wslcHostName = null;

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => _route.CreateStandInAsync(Service(new FakeEngine("windows")), wslc, "net", TestContext.Current.CancellationToken));

		Assert.Contains("hostLoopback", exception.Message, StringComparison.Ordinal);
		Assert.Empty(wslc.Pulled);
	}

	[Fact]
	public async Task AWindowsStandInForwardsThroughARelayOnTheGatewayAddress()
	{
		FakeEngine windows = new("windows");

		StandIn standIn = await _route.CreateStandInAsync(Service(new FakeEngine("wslc")), windows, "net", TestContext.Current.CancellationToken);

		(IPAddress address, IPEndPoint target) = Assert.Single(_relays);
		Assert.Equal(IPAddress.Parse("172.20.0.1"), address);
		Assert.Equal(new IPEndPoint(IPAddress.Loopback, 50080), target);
		Assert.Equal(StandInCommands.WindowsImage("ltsc2025"), standIn.Parameters.Image);
		Assert.Equal([StandInCommands.WindowsImage("ltsc2025")], windows.Pulled);
		string script = Encoding.Unicode.GetString(Convert.FromBase64String(standIn.Parameters.Cmd![^1]));
		Assert.Contains("[Forwarder]::Listen($listener, '172.20.0.1', 42800)", script, StringComparison.Ordinal);
		Assert.Contains("TcpListener([System.Net.IPAddress]::Any, 80)", script, StringComparison.Ordinal);
		Assert.Single(_powershell.Commands);
		Assert.Equal(StandInCommands.ReadyMessage, standIn.ReadyMessage);
		Assert.NotNull(standIn.Resources);
	}

	[Fact]
	public async Task ASubnetTheEngineDoesNotReportIsTakenFromTheAdapterOfTheHost()
	{
		FakeEngine windows = new("windows") { Gateway = IPAddress.Parse("172.27.79.1"), Subnet = IPNetwork.Parse("0.0.0.0/0") };
		_prefixLength = 20;

		_ = await _route.CreateStandInAsync(Service(new FakeEngine("wsl")), windows, "net", TestContext.Current.CancellationToken);

		CliCommand rule = Assert.Single(_powershell.Commands);
		Assert.Contains("-LocalAddress 172.27.79.1 -RemoteAddress 172.27.64.0/20 ", rule.Arguments[^1], StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(0)]
	public async Task WithoutASubnetNeitherARuleNorARelayIsMade(int? prefixLength)
	{
		FakeEngine windows = new("windows") { Subnet = IPNetwork.Parse("0.0.0.0/0") };
		_prefixLength = prefixLength;

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => _route.CreateStandInAsync(Service(new FakeEngine("wsl")), windows, "net", TestContext.Current.CancellationToken));

		Assert.Contains("172.20.0.1", exception.Message, StringComparison.Ordinal);
		Assert.Empty(_powershell.Commands);
		Assert.Empty(_relays);
	}

	[Fact]
	public async Task AWslcStandInReachesAWslServiceThroughTheHostName()
	{
		FakeEngine wslc = new("wslc");

		StandIn standIn = await _route.CreateStandInAsync(Service(new FakeEngine("wsl")), wslc, "net", TestContext.Current.CancellationToken);

		Assert.Equal(["socat -t 600 TCP-LISTEN:80,fork,reuseaddr TCP:host.wslc.internal:50080 & wait"], standIn.Parameters.Cmd);
		Assert.Null(standIn.Connect);
		Assert.Empty(_powershell.Commands);
		Assert.Empty(_relays);
	}

	[Fact]
	public async Task AWslStandInReachesAWslcServiceThroughATunnelOpenedFromTheHost()
	{
		FakeEngine wsl = new("wsl");

		StandIn standIn = await _route.CreateStandInAsync(Service(new FakeEngine("wslc")), wsl, "net", TestContext.Current.CancellationToken);

		Assert.Equal(StandInCommands.SshImage, standIn.Parameters.Image);
		Assert.Contains("@sha256:", StandInCommands.SshImage, StringComparison.Ordinal);
		Assert.Equal([StandInCommands.SshImage], wsl.Pulled);
		Assert.Equal(["/bin/sh", "-c"], standIn.Parameters.Entrypoint);
		string command = Assert.Single(standIn.Parameters.Cmd!);
		Assert.Contains("-p 2222 ", command, StringComparison.Ordinal);
		Assert.Contains("GatewayPorts=yes", command, StringComparison.Ordinal);
		Assert.Equal(2222, standIn.ConnectPort);
		Assert.Contains("2222/tcp", standIn.Parameters.HostConfig!.PortBindings!.Keys);
		Assert.Empty(_powershell.Commands);
		Assert.Empty(_relays);

		_ = await standIn.Connect!(32768, TestContext.Current.CancellationToken);

		(int port, string password, IReadOnlyList<(ushort Listen, ushort Target)> forwards) = Assert.Single(_tunnels);
		Assert.Equal(32768, port);
		Assert.Equal(password, Assert.Single(standIn.Parameters.Env!)["PASSWORD=".Length..]);
		Assert.Equal([((ushort)80, (ushort)50080)], forwards);
	}

	[Fact]
	public async Task EachTunnelStandInHasAPasswordOfItsOwn()
	{
		StandIn first = await _route.CreateStandInAsync(Service(new FakeEngine("wslc")), new FakeEngine("wsl"), "net", TestContext.Current.CancellationToken);
		StandIn second = await _route.CreateStandInAsync(Service(new FakeEngine("wslc")), new FakeEngine("wsl"), "net", TestContext.Current.CancellationToken);

		Assert.NotEqual(Assert.Single(first.Parameters.Env!), Assert.Single(second.Parameters.Env!));
	}

	[Fact]
	public async Task TheTunnelServerLeavesThePortsOfTheServiceFree()
	{
		ServiceMember service = new("a", new FakeEngine("wslc"), ["sftp"], [new ServicePort(22, "tcp", 50022), new ServicePort(2222, "tcp", 52222)]);

		StandIn standIn = await _route.CreateStandInAsync(service, new FakeEngine("wsl"), "net", TestContext.Current.CancellationToken);

		Assert.Equal(2223, standIn.ConnectPort);
		Assert.Contains("-p 2223 ", Assert.Single(standIn.Parameters.Cmd!), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ltsc2022")]
	[InlineData("ltsc2025")]
	public void TheStandInImagesArePinnedByDigest(string tag)
	{
		Assert.Contains("@sha256:", StandInCommands.WindowsImage(tag), StringComparison.Ordinal);
		Assert.Contains("@sha256:", StandInCommands.LinuxImage, StringComparison.Ordinal);
	}

	private static ServiceMember Service(IContainerRuntime runtime)
		=> new("a", runtime, ["web"], [new ServicePort(80, "tcp", 50080)]);

	private sealed class Relay : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
