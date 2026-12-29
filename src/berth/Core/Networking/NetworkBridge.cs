#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Joins the parts that a network has on several engines: each service that publishes ports gets a stand-in, under the
/// same names and ports, on every other engine that has members of the network and that a route connects it to. Only TCP
/// is forwarded.
/// </summary>
/// <remarks>The network has to exist on an engine before a member of that engine joins.</remarks>
internal sealed class NetworkBridge : IAsyncDisposable
{
	private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMinutes(2);

	private static readonly TimeSpan ReadyInterval = TimeSpan.FromMilliseconds(500);

	private readonly SemaphoreSlim _gate = new(1, 1);

	private readonly List<ServiceMember> _members = [];

	private readonly Dictionary<(string Member, string Engine), (IContainerRuntime Runtime, string Container, IReadOnlyList<IAsyncDisposable> Resources)> _standIns = [];

	private readonly string _network;

	private readonly IStandInRoute _route;

	private readonly IReadOnlyDictionary<string, string> _labels;

	private bool _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="NetworkBridge" /> class.
	/// </summary>
	/// <param name="network">The name of the network, the same on every engine.</param>
	/// <param name="route">How a stand-in reaches its service.</param>
	/// <param name="labels">The labels of each stand-in, among them those by which the session is cleaned up.</param>
	public NetworkBridge(string network, IStandInRoute route, IReadOnlyDictionary<string, string> labels)
	{
		ArgumentException.ThrowIfNullOrEmpty(network);
		ArgumentNullException.ThrowIfNull(route);
		ArgumentNullException.ThrowIfNull(labels);

		_network = network;
		_route = route;
		_labels = labels;
	}

	/// <summary>
	/// Adds a started container, or replaces it after a restart gave it other ports, and creates the missing stand-ins.
	/// </summary>
	/// <param name="member">The container.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	/// <exception cref="NotSupportedException">A port that would have to be forwarded is not a TCP port.</exception>
	/// <remarks>
	/// A member without names and ports is a container that has not started yet: the stand-ins it needs exist and listen
	/// when the call returns. It changes nothing for a container that is a member already.
	/// </remarks>
	public async Task JoinAsync(ServiceMember member, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(member);

		await _gate.WaitAsync(cancellationToken)
			.ConfigureAwait(false);

		try
		{
			if (member.Names.Count == 0 && member.Ports.Count == 0 && _members.Any(item => item.Id == member.Id))
			{
				return;
			}

			// The stand-ins on the engine of the member stay: it may already call other services through them.
			await RemoveMemberAsync(member.Id, member.Runtime.Name)
				.ConfigureAwait(false);

			foreach (ServiceMember other in _members)
			{
				if (_route.Connects(member.Runtime, other.Runtime))
				{
					ThrowIfNotForwardable(member);
				}

				if (_route.Connects(other.Runtime, member.Runtime))
				{
					ThrowIfNotForwardable(other);
				}
			}

			_members.Add(member);

			IContainerRuntime[] engines = [.. _members.Select(static item => item.Runtime).DistinctBy(static runtime => runtime.Name)];

			foreach (ServiceMember service in _members.Where(static item => item.Ports.Count > 0))
			{
				foreach (IContainerRuntime engine in engines)
				{
					if (engine.Name != service.Runtime.Name && _route.Connects(service.Runtime, engine) && !_standIns.ContainsKey((service.Id, engine.Name)))
					{
						await CreateStandInAsync(service, engine, cancellationToken)
							.ConfigureAwait(false);
					}
				}
			}
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>
	/// Removes a container and its stand-ins. An engine that loses its last member loses its stand-ins too.
	/// </summary>
	/// <param name="id">The container id.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	public async Task LeaveAsync(string id, CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken)
			.ConfigureAwait(false);

		try
		{
			await RemoveMemberAsync(id)
				.ConfigureAwait(false);
		}
		finally
		{
			_ = _gate.Release();
		}
	}

	/// <summary>
	/// Removes every stand-in, which has to happen before the network is deleted.
	/// </summary>
	/// <returns>A <see cref="ValueTask" /> that represents the asynchronous operation.</returns>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		await _gate.WaitAsync()
			.ConfigureAwait(false);

		try
		{
			await RemoveStandInsAsync(static _ => true)
				.ConfigureAwait(false);

			_members.Clear();
			_disposed = true;
		}
		finally
		{
			_ = _gate.Release();
		}

		_gate.Dispose();
	}

	private static void ThrowIfNotForwardable(ServiceMember member)
	{
		if (member.Ports.FirstOrDefault(static port => port.Protocol != "tcp") is { } port)
		{
			throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture, $"Port {port.ContainerPort}/{port.Protocol} of the container '{(member.Names.Count > 0 ? member.Names[0] : member.Id)}' cannot be reached from another engine: containers on different engines reach each other over TCP only."));
		}
	}

	private static async Task RemoveContainerAsync(IContainerRuntime runtime, string id)
	{
		try
		{
			// Cleanup runs even when the caller was cancelled.
			await runtime.Containers.RemoveAsync(id, CancellationToken.None)
				.ConfigureAwait(false);
		}
		catch (DockerApiException)
		{
			// The container is gone, or the session cleanup removes it by its labels.
		}
	}

	private async Task CreateStandInAsync(ServiceMember service, IContainerRuntime engine, CancellationToken cancellationToken)
	{
		StandIn standIn = await _route.CreateStandInAsync(service, engine, _network, cancellationToken)
			.ConfigureAwait(false);

		CreateContainerParameters parameters = standIn.Parameters;
		bool started = false;
		string? id = null;

		parameters.NetworkingConfig = new NetworkingConfig
		{
			EndpointsConfig = new Dictionary<string, EndpointSettings>(StringComparer.Ordinal)
			{
				[_network] = new EndpointSettings { Aliases = [.. service.Names] },
			},
		};

		Dictionary<string, EmptyStruct> exposed = service.Ports.ToDictionary(
			static port => string.Create(CultureInfo.InvariantCulture, $"{port.ContainerPort}/{port.Protocol}"),
			static _ => default(EmptyStruct),
			StringComparer.Ordinal);

		// What the stand-in itself listens on, beside the ports of the service.
		foreach (string key in parameters.ExposedPorts?.Keys ?? [])
		{
			exposed[key] = default;
		}

		parameters.ExposedPorts = exposed;

		foreach ((string key, string value) in _labels)
		{
			parameters.Labels[key] = value;
		}

		List<IAsyncDisposable> resources = standIn.Resources is null ? [] : [standIn.Resources];

		try
		{
			id = await engine.Containers.CreateAsync(parameters, cancellationToken)
				.ConfigureAwait(false);

			await engine.Containers.StartAsync(id, cancellationToken)
				.ConfigureAwait(false);

			if (standIn.ReadyMessage is { } message)
			{
				await WaitForMessageAsync(engine, id, message, cancellationToken)
					.ConfigureAwait(false);
			}

			if (standIn.Connect is { } connect)
			{
				ushort port = await GetPublishedPortAsync(engine, id, standIn.ConnectPort, cancellationToken)
					.ConfigureAwait(false);

				resources.Add(await connect(port, cancellationToken)
					.ConfigureAwait(false));
			}

			started = true;
			_standIns.Add((service.Id, engine.Name), (engine, id, resources));
		}
		finally
		{
			if (!started)
			{
				await RemoveStandInAsync(engine, id, resources)
					.ConfigureAwait(false);
			}
		}
	}

	// What runs outside the container may talk to it until it is released, so the container goes last, and goes even when
	// the release fails.
	private static async Task RemoveStandInAsync(IContainerRuntime runtime, string? container, IReadOnlyList<IAsyncDisposable> resources)
	{
		try
		{
			await DisposeResourcesAsync(resources)
				.ConfigureAwait(false);
		}
		finally
		{
			if (container is not null)
			{
				await RemoveContainerAsync(runtime, container)
					.ConfigureAwait(false);
			}
		}
	}

	private static async Task DisposeResourcesAsync(IReadOnlyList<IAsyncDisposable> resources)
	{
		// What was added last uses what was added before it.
		for (int index = resources.Count - 1; index >= 0; index--)
		{
			await resources[index].DisposeAsync()
				.ConfigureAwait(false);
		}
	}

	// The engine can list a published port a moment after the start.
	private static async Task<ushort> GetPublishedPortAsync(IContainerRuntime engine, string id, ushort containerPort, CancellationToken cancellationToken)
	{
		string key = string.Create(CultureInfo.InvariantCulture, $"{containerPort}/tcp");
		long deadline = Environment.TickCount64 + (long)ReadyTimeout.TotalMilliseconds;

		while (true)
		{
			ContainerInspectResponse container = await engine.Containers.InspectAsync(id, cancellationToken)
				.ConfigureAwait(false);

			if (container.NetworkSettings?.Ports is { } ports
				&& ports.TryGetValue(key, out IList<PortBinding>? bindings)
				&& bindings is { Count: > 0 }
				&& ushort.TryParse(bindings[0].HostPort, NumberStyles.None, CultureInfo.InvariantCulture, out ushort port))
			{
				return port;
			}

			if (Environment.TickCount64 >= deadline)
			{
				throw new TimeoutException($"The '{engine.Name}' runtime published no port {key} of the stand-in '{id}'.");
			}

			await Task.Delay(ReadyInterval, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private static async Task WaitForMessageAsync(IContainerRuntime engine, string id, string message, CancellationToken cancellationToken)
	{
		long deadline = Environment.TickCount64 + (long)ReadyTimeout.TotalMilliseconds;

		while (true)
		{
			using MemoryStream output = new();
			using MemoryStream error = new();

			await engine.Containers.ReadLogsAsync(id, new ContainerLogsRequest(), output, error, cancellationToken)
				.ConfigureAwait(false);

			if (Encoding.UTF8.GetString(output.ToArray()).Contains(message, StringComparison.Ordinal))
			{
				return;
			}

			if (Environment.TickCount64 >= deadline)
			{
				throw new TimeoutException($"The stand-in '{id}' on the '{engine.Name}' runtime did not become ready: {Encoding.UTF8.GetString(error.ToArray())}");
			}

			await Task.Delay(ReadyInterval, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private async Task RemoveMemberAsync(string id, string? staying = null)
	{
		if (_members.RemoveAll(member => member.Id == id) == 0)
		{
			return;
		}

		HashSet<string> engines = new(_members.Select(static member => member.Runtime.Name), StringComparer.Ordinal);

		if (staying is not null)
		{
			_ = engines.Add(staying);
		}

		await RemoveStandInsAsync(key => key.Member == id || !engines.Contains(key.Engine))
			.ConfigureAwait(false);
	}

	private async Task RemoveStandInsAsync(Func<(string Member, string Engine), bool> selected)
	{
		foreach ((string Member, string Engine) key in _standIns.Keys.Where(selected).ToArray())
		{
			(IContainerRuntime runtime, string container, IReadOnlyList<IAsyncDisposable> resources) = _standIns[key];

			_ = _standIns.Remove(key);

			await RemoveStandInAsync(runtime, container, resources)
				.ConfigureAwait(false);
		}
	}
}
