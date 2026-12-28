#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Containers;
using GoldBull.Berth.Models;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Windows;
using GoldBull.Berth.Volumes;

using Microsoft.Extensions.Logging;

namespace GoldBull.Berth.Compose;

/// <summary>
/// The running resources of a compose project: each service starts after those it depends on.
/// </summary>
/// <remarks>
/// Services of different engines reach each other through a shared network. Its ports that a service declares with
/// <c>ports</c> or <c>expose</c> are then published, which is what the other engine forwards to.
/// </remarks>
internal sealed class ComposeDeployment : IAsyncDisposable
{
	private readonly ComposeProject _project;

	private readonly IComposeResources _resources;

	private readonly Func<IReadOnlyList<CreateContainerParameters>, string> _selectLinuxRuntime;

	private readonly Dictionary<string, IContainer> _services = new(StringComparer.Ordinal);

	private readonly Dictionary<(string Network, bool Windows), INetwork> _networks = [];

	private readonly Dictionary<(string Volume, string Runtime), IVolume> _volumes = [];

	public ComposeDeployment(ComposeProject project, IComposeResources resources, Func<IReadOnlyList<CreateContainerParameters>, string> selectLinuxRuntime)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(resources);
		ArgumentNullException.ThrowIfNull(selectLinuxRuntime);

		_project = project;
		_resources = resources;
		_selectLinuxRuntime = selectLinuxRuntime;
	}

	/// <summary>
	/// Creates the deployment of a project on the engines of this machine.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <param name="runtime">The configured engine of the Linux services, or <see langword="null" /> for the one of this host.</param>
	/// <param name="logger">The logger.</param>
	/// <returns>The deployment.</returns>
	public static ComposeDeployment Create(ComposeProject project, string? runtime, ILogger logger)
		=> new(
			project,
			new ComposeResources(logger),
			services => ComposeSettings.SelectLinuxRuntime(services, RuntimeProvider.Get(runtime), RuntimeProvider.Get, RuntimeProvider.GetUnavailableReason, logger));

	/// <summary>
	/// Gets the containers by the name of their service.
	/// </summary>
	public IReadOnlyDictionary<string, IContainer> Services => _services;

	/// <summary>
	/// Makes the networks, the volumes and the containers and starts them in the order of their dependencies.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when every service has started.</returns>
	/// <exception cref="ComposeServiceFailedException">A dependency did not become what another service waits for.</exception>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		IReadOnlyList<ComposeService> ordered = Order();

		// One engine for all Linux services, chosen before anything is made on one.
		CreateContainerParameters[] linux = [.. ordered.Where(static service => service.Platform == ComposePlatform.Linux).Select(Preview)];
		string linuxRuntime = linux.Length > 0 ? _selectLinuxRuntime(linux) : string.Empty;

		foreach (ComposeService service in ordered)
		{
			CreateService(service, linuxRuntime);
		}

		foreach (INetwork network in _networks.Values)
		{
			await network.CreateAsync(cancellationToken)
				.ConfigureAwait(false);
		}

		foreach (IVolume volume in _volumes.Values)
		{
			await volume.CreateAsync(cancellationToken)
				.ConfigureAwait(false);
		}

		Dictionary<string, Task> started = new(StringComparer.Ordinal);

		foreach (ComposeService service in ordered)
		{
			started.Add(service.Name, StartServiceAsync(service, started, cancellationToken));
		}

		await Task.WhenAll(started.Values)
			.ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		IEnumerable<IAsyncDisposable> resources = _services.Values
			.Reverse()
			.Concat<IAsyncDisposable>(_networks.Values)
			.Concat(_volumes.Values)
			.ToArray();

		_services.Clear();
		_networks.Clear();
		_volumes.Clear();

		foreach (IAsyncDisposable resource in resources)
		{
			await resource.DisposeAsync()
				.ConfigureAwait(false);
		}
	}

	private CreateContainerParameters Preview(ComposeService service)
	{
		CreateContainerParameters parameters = new();

		ComposeSettings.Apply(parameters, new ComposeServicePlan
		{
			Service = service,
			Project = _project.Name,
			Runtime = string.Empty,
			ExternalNetworks = [],
			Aliases = [],
			Mounts = service.Mounts,
			Ports = service.Ports,
		});

		return parameters;
	}

	// A service that is left out, by a profile for example, fails only the services that require it.
	private List<ComposeService> Order()
	{
		List<ComposeService> ordered = [];
		HashSet<string> visited = new(StringComparer.Ordinal);
		HashSet<string> path = new(StringComparer.Ordinal);

		foreach (ComposeService service in _project.Services.Values)
		{
			Visit(service);
		}

		return ordered;

		void Visit(ComposeService service)
		{
			if (visited.Contains(service.Name))
			{
				return;
			}

			if (!path.Add(service.Name))
			{
				throw new InvalidOperationException($"The compose services depend on each other in a circle, through '{service.Name}'.");
			}

			foreach ((string name, ComposeDependency dependency) in service.DependsOn)
			{
				if (_project.Services.TryGetValue(name, out ComposeService? other))
				{
					Visit(other);
				}
				else if (dependency.Required)
				{
					throw new InvalidOperationException($"The compose service '{service.Name}' depends on '{name}', which is not part of the project.");
				}
			}

			_ = path.Remove(service.Name);
			_ = visited.Add(service.Name);
			ordered.Add(service);
		}
	}

	private void CreateService(ComposeService service, string linuxRuntime)
	{
		bool windows = service.Platform == ComposePlatform.Windows;
		string runtime = windows ? WindowsRuntime.RuntimeName : linuxRuntime;
		List<INetwork> networks = [];
		List<string> externalNetworks = [];
		bool acrossEngines = false;

		foreach (string key in service.Networks.Keys)
		{
			ComposeResource network = _project.Networks.TryGetValue(key, out ComposeResource? found)
				? found
				: throw new InvalidOperationException($"The compose service '{service.Name}' uses the network '{key}', which the project does not define.");

			ComposeService[] members = [.. _project.Services.Values.Where(member => member.Networks.ContainsKey(key))];
			bool shared = members.Select(static member => member.Platform).Distinct().Count() > 1;

			if (network.External)
			{
				if (shared)
				{
					throw new NotSupportedException($"The external network '{key}' cannot connect Linux and Windows services.");
				}

				externalNetworks.Add(network.Name);
				continue;
			}

			acrossEngines |= shared;

			// A network of Linux and Windows services is made on the Linux engine; the Windows engine gets a copy.
			bool onWindows = members.All(static member => member.Platform == ComposePlatform.Windows);

			if (!_networks.TryGetValue((key, onWindows), out INetwork? resource))
			{
				resource = _resources.CreateNetwork(network, onWindows ? WindowsRuntime.RuntimeName : linuxRuntime, onWindows);
				_networks.Add((key, onWindows), resource);
			}

			networks.Add(resource);
		}

		ComposeDependency[] dependents =
		[
			.. _project.Services.Values
				.Where(other => other.DependsOn.ContainsKey(service.Name))
				.Select(other => other.DependsOn[service.Name]),
		];

		ComposeServicePlan plan = new()
		{
			Service = service,
			Project = _project.Name,
			Runtime = runtime,
			ExternalNetworks = externalNetworks,
			Aliases = [.. service.Networks.Values.SelectMany(static aliases => aliases).Prepend(service.Name).Distinct(StringComparer.Ordinal)],
			Mounts = [.. service.Mounts.Select(mount => Resolve(service, mount, runtime))],
			Ports = acrossEngines
				? [.. service.Ports, .. service.Expose.Where(port => !service.Ports.Any(published => ComposeSettings.Key(published) == ComposeSettings.Key(port)))]
				: service.Ports,
			AwaitHealthy = dependents.Any(static dependency => dependency.Condition == ComposeCondition.Healthy),
			AwaitCompleted = dependents.Any(static dependency => dependency.Condition == ComposeCondition.CompletedSuccessfully),
		};

		_services.Add(service.Name, _resources.CreateContainer(plan, networks));
	}

	// A named volume is one per engine: two engines cannot share the data.
	private ComposeMount Resolve(ComposeService service, ComposeMount mount, string runtime)
	{
		if (mount.Type != "volume" || mount.Source is null)
		{
			return mount;
		}

		ComposeResource volume = _project.Volumes.TryGetValue(mount.Source, out ComposeResource? found)
			? found
			: throw new InvalidOperationException($"The compose service '{service.Name}' uses the volume '{mount.Source}', which the project does not define.");

		if (!volume.External && !_volumes.ContainsKey((mount.Source, runtime)))
		{
			_volumes.Add((mount.Source, runtime), _resources.CreateVolume(volume, runtime));
		}

		return mount with { Source = volume.Name };
	}

	private async Task StartServiceAsync(ComposeService service, Dictionary<string, Task> started, CancellationToken cancellationToken)
	{
		foreach ((string name, ComposeDependency dependency) in service.DependsOn)
		{
			if (!started.TryGetValue(name, out Task? start))
			{
				continue;
			}

			await start
				.ConfigureAwait(false);

			if (dependency.Condition == ComposeCondition.CompletedSuccessfully && dependency.Required)
			{
				await ThrowIfFailedAsync(name, cancellationToken)
					.ConfigureAwait(false);
			}
		}

		IContainer container = _services[service.Name];

		try
		{
			await container.StartAsync(cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException && IsAwaited(service.Name))
		{
			throw await FailureAsync(service.Name, "did not become what another service waits for", exception, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private bool IsAwaited(string name)
		=> _project.Services.Values.Any(other => other.DependsOn.TryGetValue(name, out ComposeDependency? dependency) && dependency.Condition != ComposeCondition.Started);

	private async Task ThrowIfFailedAsync(string name, CancellationToken cancellationToken)
	{
		long exitCode = await _services[name].GetExitCodeAsync(cancellationToken)
			.ConfigureAwait(false);

		if (exitCode != 0)
		{
			throw await FailureAsync(name, $"ended with exit code {exitCode}", null, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private async Task<ComposeServiceFailedException> FailureAsync(string name, string what, Exception? exception, CancellationToken cancellationToken)
	{
		(string output, string error) = await _services[name].GetLogsAsync(ct: cancellationToken)
			.ConfigureAwait(false);

		InvalidOperationException failure = new($"The compose service '{name}' {what}. Its log:{Environment.NewLine}{output}{error}", exception);

		return new ComposeServiceFailedException(_project.Name, [new KeyValuePair<string, Exception>(name, failure)]);
	}
}
