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
		=> CreateBuilder(plan, networks).Build();

	/// <summary>
	/// Makes the builder of a container, which needs no engine until it builds.
	/// </summary>
	/// <param name="plan">The service.</param>
	/// <param name="networks">The networks of the service that the project makes.</param>
	/// <returns>The builder.</returns>
	internal ContainerBuilder CreateBuilder(ComposeServicePlan plan, IReadOnlyList<INetwork> networks)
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

		builder = builder.WithWaitStrategy(Waits(plan, windows));

		return builder;
	}

	// A builder keeps only the last strategy it is given, so everything a service is awaited for goes into one, each part
	// with its own settings. Health comes first, so that an unhealthy container fails at once; the end comes last, as a
	// strategy that expects a running container fails once it has ended.
	private static WaitForContainerOS Waits(ComposeServicePlan plan, bool windows)
	{
		WaitForContainerOS wait = windows ? new WaitForContainerWindows() : new WaitForContainerUnix();

		if (plan.AwaitHealthy)
		{
			_ = wait.AddCustomWaitStrategy(new UntilComposeServiceIsHealthy());
		}

		foreach (ushort port in plan.AwaitPorts)
		{
			_ = wait.UntilInternalTcpPortIsAvailable(port);
		}

		foreach (IWaitForContainerOS own in plan.Waits)
		{
			_ = wait.Add(own.Build());
		}

		if (plan.AwaitCompleted)
		{
			// Checked once per turn only, so that the end of the container is not an error of the start.
			_ = wait.AddCustomWaitStrategy(new UntilComposeServiceHasEnded(), static strategy => strategy.WithMode(WaitStrategyMode.OneShot));
		}

		return wait;
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "The compose service {Service} asks for the restart policy '{Policy}', which is not applied: its container is not restarted")]
	private static partial void LogNoRestart(ILogger logger, string service, string policy);
}
