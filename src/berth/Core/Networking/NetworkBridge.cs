#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Models;
using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Networking;

/// <summary>
/// Joins the parts that a network has on several engines: each service that publishes ports gets a stand-in, under the
/// same names and ports, on every other engine that has members of the network. Only TCP is forwarded.
/// </summary>
/// <remarks>The network has to exist on an engine before a member of that engine joins.</remarks>
internal sealed class NetworkBridge : IAsyncDisposable
{
	private readonly SemaphoreSlim _gate = new(1, 1);

	private readonly List<ServiceMember> _members = [];

	private readonly Dictionary<(string Member, string Engine), (IContainerRuntime Runtime, string Container)> _standIns = [];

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
	public async Task JoinAsync(ServiceMember member, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(member);

		await _gate.WaitAsync(cancellationToken)
			.ConfigureAwait(false);

		try
		{
			await RemoveMemberAsync(member.Id)
				.ConfigureAwait(false);

			foreach (ServiceMember other in _members.Where(other => other.Runtime.Name != member.Runtime.Name))
			{
				ThrowIfNotForwardable(member);
				ThrowIfNotForwardable(other);
			}

			_members.Add(member);

			IContainerRuntime[] engines = [.. _members.Select(static item => item.Runtime).DistinctBy(static runtime => runtime.Name)];

			foreach (ServiceMember service in _members.Where(static item => item.Ports.Count > 0))
			{
				foreach (IContainerRuntime engine in engines)
				{
					if (engine.Name != service.Runtime.Name && !_standIns.ContainsKey((service.Id, engine.Name)))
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
		CreateContainerParameters parameters = await _route.CreateStandInAsync(service, engine, cancellationToken)
			.ConfigureAwait(false);

		parameters.NetworkingConfig = new NetworkingConfig
		{
			EndpointsConfig = new Dictionary<string, EndpointSettings>(StringComparer.Ordinal)
			{
				[_network] = new EndpointSettings { Aliases = [.. service.Names] },
			},
		};

		parameters.ExposedPorts = service.Ports.ToDictionary(
			static port => string.Create(CultureInfo.InvariantCulture, $"{port.ContainerPort}/{port.Protocol}"),
			static _ => default(EmptyStruct),
			StringComparer.Ordinal);

		foreach ((string key, string value) in _labels)
		{
			parameters.Labels[key] = value;
		}

		string id = await engine.Containers.CreateAsync(parameters, cancellationToken)
			.ConfigureAwait(false);

		bool started = false;

		try
		{
			await engine.Containers.StartAsync(id, cancellationToken)
				.ConfigureAwait(false);

			started = true;
			_standIns.Add((service.Id, engine.Name), (engine, id));
		}
		finally
		{
			if (!started)
			{
				await RemoveContainerAsync(engine, id)
					.ConfigureAwait(false);
			}
		}
	}

	private async Task RemoveMemberAsync(string id)
	{
		if (_members.RemoveAll(member => member.Id == id) == 0)
		{
			return;
		}

		HashSet<string> engines = new(_members.Select(static member => member.Runtime.Name), StringComparer.Ordinal);

		await RemoveStandInsAsync(key => key.Member == id || !engines.Contains(key.Engine))
			.ConfigureAwait(false);
	}

	private async Task RemoveStandInsAsync(Func<(string Member, string Engine), bool> selected)
	{
		foreach ((string Member, string Engine) key in _standIns.Keys.Where(selected).ToArray())
		{
			(IContainerRuntime runtime, string container) = _standIns[key];

			await RemoveContainerAsync(runtime, container)
				.ConfigureAwait(false);

			_ = _standIns.Remove(key);
		}
	}
}
