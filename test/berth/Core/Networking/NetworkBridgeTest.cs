#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Networking;
using GoldBull.Berth.Runtimes.Cli;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

public sealed class NetworkBridgeTest : IAsyncLifetime
{
	private readonly FakeEngine _linux = new("wslc");

	private readonly FakeEngine _windows = new("windows");

	private readonly Route _route = new();

	private readonly NetworkBridge _bridge;

	public NetworkBridgeTest()
	{
		_bridge = new NetworkBridge("net", _route, new Dictionary<string, string> { { "session", "1" } });
	}

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public ValueTask DisposeAsync() => _bridge.DisposeAsync();

	[Fact]
	public async Task MembersOfOneEngineNeedNoStandIn()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _linux, ["web"], Tcp(80)));

		Assert.Empty(_linux.Existing);
	}

	[Fact]
	public async Task ADependencyIsReachableBeforeTheDependentStarts()
	{
		_route.ReadyMessage = "listening";
		_linux.Logs = _windows.Logs = "listening";
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));

		await JoinAsync(new ServiceMember("b", _windows, [], []));

		Assert.Equal("stand-in-for-a-on-windows", Assert.Single(_windows.Existing).Value.Image);
		Assert.Single(_windows.Started);

		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		Assert.Empty(_windows.Removed);
		Assert.Single(_windows.Started);
		Assert.Single(_linux.Started);
	}

	[Fact]
	public async Task AnExpectedContainerThatJoinedBeforeKeepsItsStandIns()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		await JoinAsync(new ServiceMember("b", _windows, [], []));

		Assert.Empty(_linux.Removed);
		Assert.Empty(_windows.Removed);
	}

	[Fact]
	public async Task AnExpectedContainerThatLeavesTakesTheStandInsOnItsEngine()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(new ServiceMember("b", _windows, [], []));

		await _bridge.LeaveAsync("b", TestContext.Current.CancellationToken);

		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task EnginesWithoutARouteGetNoStandIn()
	{
		_route.Unconnected = true;

		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432), new ServicePort(53, "udp", 50053)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		Assert.Empty(_linux.Existing);
		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task WhatRunsForAStandInEndsWithIt()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		await _bridge.LeaveAsync("a", TestContext.Current.CancellationToken);

		Assert.All(_route.Created, static resources => Assert.True(resources.Disposed));
	}

	[Fact]
	public async Task WhatRunsForAStandInThatDoesNotStartEnds()
	{
		_windows.FailStart = true;
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => JoinAsync(Member("b", _windows, ["web"], Tcp(80))));

		Assert.True(Assert.Single(_route.Created).Disposed);
		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task AStandInIsConnectedToOnItsPublishedPortAfterItStarted()
	{
		_route.ConnectPort = 2222;

		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));

		Assert.Equal([(1, FakeEngine.PublishedPort)], _route.Connections);
		CreateContainerParameters standIn = Assert.Single(_windows.Existing).Value;
		Assert.Equal(["5432/tcp", "2222/tcp"], standIn.ExposedPorts!.Keys);

		await _bridge.LeaveAsync("a", TestContext.Current.CancellationToken);

		Assert.All(_route.Created, static resources => Assert.True(resources.Disposed));
		Assert.True(_route.Connection.Disposed);
	}

	[Fact]
	public async Task AStandInThatCannotBeConnectedToIsRemoved()
	{
		_route.ConnectPort = 2222;
		_route.FailConnect = true;
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));

		_ = await Assert.ThrowsAsync<IOException>(() => JoinAsync(Member("b", _windows, ["client"])));

		Assert.Empty(_windows.Existing);
		Assert.True(Assert.Single(_route.Created).Disposed);
	}

	[Fact]
	public async Task WhatUsesAStandInIsReleasedWhileItsContainerStillRuns()
	{
		List<int> containersAtRelease = [];
		_route.ConnectPort = 2222;
		_route.Connection.Released = () => containersAtRelease.Add(_windows.Existing.Count);
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));

		await _bridge.LeaveAsync("a", TestContext.Current.CancellationToken);

		Assert.Equal([1], containersAtRelease);
		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task AStandInIsRemovedWhenReleasingWhatUsesItFails()
	{
		_route.ConnectPort = 2222;
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));
		_route.Connection.Released = static () => throw new IOException("The connection is gone.");

		_ = await Assert.ThrowsAsync<IOException>(() => _bridge.LeaveAsync("a", TestContext.Current.CancellationToken));

		Assert.Empty(_windows.Existing);
		_route.Connection.Released = null;
	}

	[Fact]
	public async Task AStandInIsAwaitedUntilItSaysItListens()
	{
		_route.ReadyMessage = "listening";
		_linux.Logs = _windows.Logs = "listening";

		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		Assert.Single(_windows.Started);
	}

	[Fact]
	public async Task EachServiceGetsAStandInOnTheOtherEngine()
	{
		await JoinAsync(Member("a", _linux, ["db", "postgres"], Tcp(5432), Tcp(9187)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		CreateContainerParameters database = Assert.Single(_windows.Existing).Value;
		Assert.Equal("stand-in-for-a-on-windows", database.Image);
		(string network, EndpointSettings endpoint) = Assert.Single(database.NetworkingConfig!.EndpointsConfig!);
		Assert.Equal("net", network);
		Assert.Equal(["db", "postgres"], endpoint.Aliases);
		Assert.Equal(["5432/tcp", "9187/tcp"], database.ExposedPorts!.Keys);
		Assert.Equal("1", database.Labels["session"]);

		CreateContainerParameters web = Assert.Single(_linux.Existing).Value;
		Assert.Equal("stand-in-for-b-on-wslc", web.Image);
		Assert.Equal(["web"], web.NetworkingConfig!.EndpointsConfig!["net"].Aliases);
		Assert.Equal(["80/tcp"], web.ExposedPorts!.Keys);

		Assert.Equal(_linux.Existing.Keys, _linux.Started);
		Assert.Equal(_windows.Existing.Keys, _windows.Started);
	}

	[Fact]
	public async Task ClientWithoutPortsGetsNoStandInButReachesTheServices()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));

		_ = Assert.Single(_windows.Existing);
		Assert.Empty(_linux.Existing);
	}

	[Fact]
	public async Task ServiceHasOneStandInPerOtherEngine()
	{
		FakeEngine wsl = new("wsl");

		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));
		await JoinAsync(Member("c", wsl, ["other"]));
		await JoinAsync(Member("d", _windows, ["client-2"]));

		_ = Assert.Single(_windows.Existing);
		_ = Assert.Single(wsl.Existing);
		Assert.Empty(_linux.Existing);
	}

	[Fact]
	public async Task PortOtherThanTcpThrowsOnlyWhenItWouldBeForwarded()
	{
		await JoinAsync(Member("a", _linux, ["dns"], new ServicePort(53, "udp", 40053)));
		await JoinAsync(Member("b", _linux, ["web"], Tcp(80)));

		NotSupportedException joiningClient = await Assert.ThrowsAsync<NotSupportedException>(() => JoinAsync(Member("c", _windows, ["client"])));

		Assert.Contains("53/udp", joiningClient.Message, StringComparison.Ordinal);
		Assert.Contains("'dns'", joiningClient.Message, StringComparison.Ordinal);
		Assert.Empty(_windows.Existing);
		Assert.Empty(_linux.Existing);
	}

	[Fact]
	public async Task RestartedServiceGetsANewStandIn()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));
		string first = Assert.Single(_windows.Existing).Key;

		await JoinAsync(Member("a", _linux, ["db"], new ServicePort(5432, "tcp", 50000)));

		Assert.Equal([first], _windows.Removed);
		Assert.NotEqual(first, Assert.Single(_windows.Existing).Key);
	}

	[Fact]
	public async Task LeavingServiceTakesItsStandInAlong()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));

		await _bridge.LeaveAsync("a", TestContext.Current.CancellationToken);

		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task EngineWithoutMembersLosesItsStandIns()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["client"]));

		await _bridge.LeaveAsync("b", TestContext.Current.CancellationToken);

		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task DisposingRemovesEveryStandIn()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		await JoinAsync(Member("b", _windows, ["web"], Tcp(80)));

		await _bridge.DisposeAsync();

		Assert.Empty(_linux.Existing);
		Assert.Empty(_windows.Existing);
	}

	[Fact]
	public async Task StandInThatDoesNotStartIsRemovedAndTriedAgain()
	{
		await JoinAsync(Member("a", _linux, ["db"], Tcp(5432)));
		_windows.FailStart = true;

		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => JoinAsync(Member("b", _windows, ["client"])));

		Assert.Empty(_windows.Existing);
		_windows.FailStart = false;

		await JoinAsync(Member("b", _windows, ["client"]));

		_ = Assert.Single(_windows.Existing);
	}

	private static ServicePort Tcp(ushort port) => new(port, "tcp", (ushort)(port + 40000));

	private static ServiceMember Member(string id, IContainerRuntime runtime, string[] names, params ServicePort[] ports) => new(id, runtime, names, [.. ports]);

	private Task JoinAsync(ServiceMember member) => _bridge.JoinAsync(member, TestContext.Current.CancellationToken);

	private sealed class Resources : IAsyncDisposable
	{
		public bool Disposed { get; private set; }

		public Action? Released { get; set; }

		public ValueTask DisposeAsync()
		{
			Released?.Invoke();
			Disposed = true;
			return ValueTask.CompletedTask;
		}
	}

	private sealed class Route : IStandInRoute
	{
		public List<Resources> Created { get; } = [];

		public bool Unconnected { get; set; }

		public string? ReadyMessage { get; set; }

		public ushort ConnectPort { get; set; }

		public bool FailConnect { get; set; }

		/// <summary>Gets how many containers ran at each connection, and the port that was connected to.</summary>
		public List<(int Started, ushort Port)> Connections { get; } = [];

		public Resources Connection { get; } = new();

		public bool Connects(IContainerRuntime service, IContainerRuntime engine) => !Unconnected && service.Name != engine.Name;

		public Task<StandIn> CreateStandInAsync(ServiceMember service, IContainerRuntime engine, string network, CancellationToken cancellationToken = default)
		{
			Resources resources = new();
			Created.Add(resources);
			CreateContainerParameters parameters = new() { Image = $"stand-in-for-{service.Id}-on-{engine.Name}" };

			if (ConnectPort == 0)
			{
				return Task.FromResult(new StandIn(parameters, resources, ReadyMessage));
			}

			parameters.ExposedPorts = new Dictionary<string, EmptyStruct>(StringComparer.Ordinal) { [$"{ConnectPort}/tcp"] = default };
			FakeEngine fake = (FakeEngine)engine;

			return Task.FromResult(new StandIn(
				parameters,
				resources,
				ReadyMessage,
				ConnectPort,
				(port, _) =>
				{
					Connections.Add((fake.Started.Count, port));
					return FailConnect ? throw new IOException("Nothing answers.") : Task.FromResult<IAsyncDisposable>(Connection);
				}));
		}
	}
}
