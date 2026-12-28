#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Configurations;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Images;
using GoldBull.Berth.Networks;
using GoldBull.Berth.Volumes;

using Microsoft.Extensions.Logging;

namespace GoldBull.Berth.Compose;

/// <summary>
/// Makes the resources of a project with the builders.
/// </summary>
/// <param name="configuration">The configuration of the project, whose labels, logger and modifiers every resource takes.</param>
internal sealed partial class ComposeResources(ComposeConfiguration configuration) : IComposeResources
{
	/// <inheritdoc />
	public INetwork CreateNetwork(ComposeResource network, string runtime, bool windows)
	{
		ArgumentNullException.ThrowIfNull(network);

		NetworkBuilder builder = new NetworkBuilder()
			.WithName(network.Name)
			.WithRuntime(runtime)
			.WithLogger(configuration.Logger)
			.WithLabel(configuration.Labels);

		// A driver of a file is meant for its Linux services; the Windows engine has "nat" of its own.
		if (windows)
		{
			builder = builder.WithDriver(NetworkDriver.Nat);
		}
		else if (network.Driver is not null)
		{
			builder = builder.WithDriver(Driver(network));
		}

		builder = network.DriverOptions.Aggregate(builder, static (current, option) => current.WithOption(option.Key, option.Value));
		builder = network.Labels.Aggregate(builder, static (current, label) => current.WithLabel(label.Key, label.Value));

		return builder.Build();
	}

	private static NetworkDriver Driver(ComposeResource network)
		=> new[] { NetworkDriver.Bridge, NetworkDriver.Host, NetworkDriver.Nat }.FirstOrDefault(driver => driver.Value == network.Driver) is { Value: not null } known
			? known
			: throw new NotSupportedException($"The compose network '{network.Name}' uses the driver '{network.Driver}', which is not supported.");

	/// <inheritdoc />
	public IVolume CreateVolume(ComposeResource volume, string runtime)
	{
		ArgumentNullException.ThrowIfNull(volume);

		if (volume.Driver is not (null or "local") || volume.DriverOptions.Count > 0)
		{
			throw new NotSupportedException($"The compose volume '{volume.Name}' sets a driver or driver options, which are not supported.");
		}

		VolumeBuilder builder = new VolumeBuilder()
			.WithName(volume.Name)
			.WithRuntime(runtime)
			.WithLogger(configuration.Logger)
			.WithLabel(configuration.Labels);

		return volume.Labels.Aggregate(builder, static (current, label) => current.WithLabel(label.Key, label.Value)).Build();
	}

	/// <inheritdoc />
	public IContainer CreateContainer(ComposeServicePlan plan, IReadOnlyList<INetwork> networks)
	{
		ArgumentNullException.ThrowIfNull(plan);
		ArgumentNullException.ThrowIfNull(networks);

		ComposeService service = plan.Service;
		bool windows = service.Platform == ComposePlatform.Windows;

		if (service.Restart is not (null or "no"))
		{
			LogNoRestart(configuration.Logger, service.Name, service.Restart);
		}

		// The image is pulled for the platform it is created for.
		DockerImage image = ComposeSettings.Platform(service) is { } platform
			? new DockerImage(service.Image, new Platform(platform))
			: new DockerImage(service.Image);

		ContainerBuilder builder = new ContainerBuilder(image)
			.WithRuntime(plan.Runtime)
			.WithLogger(configuration.Logger)
			.WithLabel(configuration.Labels)
			.WithName($"{plan.Project}-{service.Name}-{plan.Instance}")
			.WithCreateParameterModifier(parameters => ComposeSettings.Apply(parameters, plan));

		// After the service, so that a modifier of the user has the last word.
		builder = (configuration.ParameterModifiers ?? []).Aggregate(builder, static (current, modifier) => current.WithCreateParameterModifier(modifier));

		builder = networks.Aggregate(builder, static (current, network) => current.WithNetwork(network));
		builder = plan.ExternalNetworks.Aggregate(builder, static (current, network) => current.WithNetwork(network));

		if (networks.Count + plan.ExternalNetworks.Count > 0)
		{
			builder = builder.WithNetworkAliases(plan.Aliases);
		}

		// Told to the builder too, so that the start waits until the engine reports the host ports.
		builder = plan.Ports
			.Select(ComposeSettings.Key)
			.Distinct(StringComparer.Ordinal)
			.Aggregate(builder, static (current, port) => current.WithPortBinding(port, true));

		IWaitForContainerOS wait = windows ? Wait.ForWindowsContainer() : Wait.ForUnixContainer();

		if (plan.AwaitHealthy)
		{
			builder = builder.WithWaitStrategy(wait.AddCustomWaitStrategy(new UntilComposeServiceIsHealthy()));
		}
		else if (plan.AwaitCompleted)
		{
			// Checked once per turn only, so that the end of the container is not an error of the start.
			builder = builder.WithWaitStrategy(wait.AddCustomWaitStrategy(new UntilComposeServiceHasEnded(), static strategy => strategy.WithMode(WaitStrategyMode.OneShot)));
		}

		if (plan.AwaitPorts.Count > 0)
		{
			IWaitForContainerOS listening = windows ? Wait.ForWindowsContainer() : Wait.ForUnixContainer();
			builder = builder.WithWaitStrategy(plan.AwaitPorts.Aggregate(listening, static (current, port) => current.UntilInternalTcpPortIsAvailable(port)));
		}

		builder = plan.Waits.Aggregate(builder, static (current, waitStrategy) => current.WithWaitStrategy(waitStrategy));

		return builder.Build();
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The compose service {Service} asks for the restart policy '{Policy}', which is not applied: its container is not restarted")]
	private static partial void LogNoRestart(ILogger logger, string service, string policy);
}
