#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Configurations;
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

	private readonly ComposeConfiguration _options;

	private readonly Dictionary<(string Service, ushort Instance), IContainer> _services = [];

	private readonly ConcurrentDictionary<string, Exception> _failures = new(StringComparer.Ordinal);

	private readonly Dictionary<(string Network, bool Windows), INetwork> _networks = [];

	private readonly Dictionary<(string Volume, string Runtime), IVolume> _volumes = [];

	public ComposeDeployment(
		ComposeProject project,
		IComposeResources resources,
		Func<IReadOnlyList<CreateContainerParameters>, string> selectLinuxRuntime,
		ComposeConfiguration? options = null)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(resources);
		ArgumentNullException.ThrowIfNull(selectLinuxRuntime);

		_project = project;
		_resources = resources;
		_selectLinuxRuntime = selectLinuxRuntime;
		_options = options ?? new ComposeConfiguration();
	}

	/// <summary>
	/// Creates the deployment of a project on the engines of this machine.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <param name="configuration">What the builder was told.</param>
	/// <returns>The deployment.</returns>
	public static ComposeDeployment Create(ComposeProject project, ComposeConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		return new ComposeDeployment(
			project,
			new ComposeResources(configuration),
			services => ComposeSettings.SelectLinuxRuntime(services, RuntimeProvider.Get(configuration.Runtime), RuntimeProvider.Get, RuntimeProvider.GetUnavailableReason, configuration.Logger),
			configuration);
	}

	/// <summary>
	/// Gets the containers by the name of their service and their number within it.
	/// </summary>
	public IReadOnlyDictionary<(string Service, ushort Instance), IContainer> Services => _services;

	/// <summary>
	/// Makes the networks, the volumes and the containers and starts them in the order of their dependencies.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when every service has started.</returns>
	/// <exception cref="ComposeServiceFailedException">A service did not start.</exception>
	/// <exception cref="ComposeServiceNotFoundException">A service that the options name is not part of the project.</exception>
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

		Dictionary<string, Task<bool>> started = new(StringComparer.Ordinal);

		foreach (ComposeService service in ordered)
		{
			started.Add(service.Name, StartServiceAsync(service, started, cancellationToken));
		}

		await Task.WhenAll(started.Values)
			.ConfigureAwait(false);

		if (!_failures.IsEmpty)
		{
			throw new ComposeServiceFailedException(_project.Name, _failures.OrderBy(static failure => failure.Key, StringComparer.Ordinal));
		}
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

		string[] requested = [.. _options.Services ?? []];

		ThrowIfUnknown(requested.Concat(_options.ScaledServices?.Keys ?? []));

		// Without a choice every service starts; a chosen one brings what it depends on.
		foreach (ComposeService service in requested.Length == 0
			? _project.Services.Values
			: requested.Concat(_options.ScaledServices?.Keys ?? []).Select(name => _project.Services[name]))
		{
			Visit(service);
		}

		IEnumerable<(string Service, ushort Instance)> named = (_options.ExposedServices ?? [])
			.Select(static exposed => (exposed.ServiceName, exposed.Instance))
			.Concat((_options.ServiceReadiness ?? []).Select(static readiness => (readiness.ServiceName, readiness.Instance)));

		foreach ((string name, ushort instance) in named)
		{
			if (!visited.Contains(name) || instance > Count(name))
			{
				throw new ComposeServiceNotFoundException(ComposeServiceName.GetDisplayName(name, instance), _project.Name);
			}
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

	private void ThrowIfUnknown(IEnumerable<string> names)
	{
		if (names.FirstOrDefault(name => !_project.Services.ContainsKey(name)) is { } unknown)
		{
			throw new ComposeServiceNotFoundException(ComposeServiceName.GetDisplayName(unknown, ComposeServiceName.FirstInstance), _project.Name);
		}
	}

	private ushort Count(string name)
		=> _options.ScaledServices is { } scaled && scaled.TryGetValue(name, out ushort count) ? count : ComposeServiceName.FirstInstance;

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

		for (ushort instance = ComposeServiceName.FirstInstance; instance <= Count(service.Name); instance++)
		{
			_services.Add((service.Name, instance), _resources.CreateContainer(Instance(plan, instance), networks));
		}
	}

	// A port that the builder exposes is published too and awaited, and readiness belongs to one instance.
	private ComposeServicePlan Instance(ComposeServicePlan plan, ushort instance)
	{
		ushort[] exposed =
		[
			.. (_options.ExposedServices ?? [])
				.Where(service => service.ServiceName == plan.Service.Name && service.Instance == instance)
				.Select(static service => service.Port)
				.Distinct(),
		];

		return plan with
		{
			Instance = instance,
			Ports = [.. plan.Ports, .. exposed.Select(static port => new ComposePort(port, "tcp")).Where(port => !plan.Ports.Any(published => ComposeSettings.Key(published) == ComposeSettings.Key(port)))],
			AwaitPorts = exposed,
			Waits =
			[
				.. (_options.ServiceReadiness ?? [])
					.Where(readiness => readiness.ServiceName == plan.Service.Name && readiness.Instance == instance)
					.Select(static readiness => readiness.WaitStrategy),
			],
		};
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

	// Tells whether every instance started. A service whose dependency did not is not started and reports nothing.
	private async Task<bool> StartServiceAsync(ComposeService service, Dictionary<string, Task<bool>> started, CancellationToken cancellationToken)
	{
		foreach ((string name, ComposeDependency dependency) in service.DependsOn)
		{
			if (started.TryGetValue(name, out Task<bool>? start) && !await start.ConfigureAwait(false) && dependency.Required)
			{
				return false;
			}
		}

		bool[] instances = await Task.WhenAll(Enumerable.Range(ComposeServiceName.FirstInstance, Count(service.Name))
				.Select(instance => StartInstanceAsync(service.Name, (ushort)instance, cancellationToken)))
			.ConfigureAwait(false);

		return instances.All(static succeeded => succeeded);
	}

	private async Task<bool> StartInstanceAsync(string service, ushort instance, CancellationToken cancellationToken)
	{
		IContainer container = _services[(service, instance)];
		Exception failure;

		try
		{
			await container.StartAsync(cancellationToken)
				.ConfigureAwait(false);

			long exitCode = container.State == TestcontainersStates.Exited
				? await container.GetExitCodeAsync(cancellationToken).ConfigureAwait(false)
				: 0;

			if (exitCode == 0)
			{
				return true;
			}

			(string output, string error) = await container.GetLogsAsync(ct: cancellationToken)
				.ConfigureAwait(false);

			failure = new ContainerNotRunningException(container.Id, output, error, exitCode, null);
		}
#pragma warning disable CA1031 // Every failure of a service is reported together with the others.
		catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
		{
			failure = exception as ContainerNotRunningException ?? await WithLogAsync(container, exception, cancellationToken)
				.ConfigureAwait(false);
		}

		_failures[ComposeServiceName.GetDisplayName(service, instance)] = failure;
		return false;
	}

	private static async Task<Exception> WithLogAsync(IContainer container, Exception exception, CancellationToken cancellationToken)
	{
		try
		{
			(string output, string error) = await container.GetLogsAsync(ct: cancellationToken)
				.ConfigureAwait(false);

			return new InvalidOperationException($"{exception.Message}{Environment.NewLine}Its log:{Environment.NewLine}{output}{error}", exception);
		}
#pragma warning disable CA1031 // A container that was never made has no log; the failure itself is what matters.
		catch (Exception logFailure) when (logFailure is not OperationCanceledException)
#pragma warning restore CA1031
		{
			return exception;
		}
	}
}
