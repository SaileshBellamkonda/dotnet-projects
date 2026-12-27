// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.EventHubs;

/// <summary>
/// The root of the configuration file of the emulator.
/// </summary>
/// <param name="UserConfig">The user configuration.</param>
[PublicAPI]
public record RootConfiguration(UserConfig UserConfig)
{
	/// <summary>
	/// Gets the user configuration.
	/// </summary>
	public UserConfig UserConfig { get; } = UserConfig;
}

/// <summary>
/// The user configuration of the emulator.
/// </summary>
/// <param name="NamespaceConfig">The namespaces.</param>
/// <param name="LoggingConfig">The logging configuration.</param>
[PublicAPI]
public record UserConfig(IReadOnlyCollection<NamespaceConfig> NamespaceConfig, LoggingConfig LoggingConfig)
{
	/// <summary>
	/// Gets the namespaces.
	/// </summary>
	public IReadOnlyCollection<NamespaceConfig> NamespaceConfig { get; } = NamespaceConfig;

	/// <summary>
	/// Gets the logging configuration.
	/// </summary>
	public LoggingConfig LoggingConfig { get; } = LoggingConfig;
}

/// <summary>
/// A namespace of the emulator.
/// </summary>
/// <param name="Type">The type of the namespace.</param>
/// <param name="Name">The name of the namespace.</param>
/// <param name="Entities">The event hubs of the namespace.</param>
[PublicAPI]
public record NamespaceConfig(string Type, string Name, IReadOnlyCollection<Entity> Entities)
{
	/// <summary>
	/// Gets the type.
	/// </summary>
	public string Type { get; } = Type;

	/// <summary>
	/// Gets the name.
	/// </summary>
	public string Name { get; } = Name;

	/// <summary>
	/// Gets the event hubs of the namespace.
	/// </summary>
	public IReadOnlyCollection<Entity> Entities { get; } = Entities;
}

/// <summary>
/// An event hub of the emulator.
/// </summary>
/// <param name="Name">The name of the event hub.</param>
/// <param name="PartitionCount">The number of partitions.</param>
/// <param name="ConsumerGroups">The consumer groups.</param>
[PublicAPI]
public record Entity(string Name, int PartitionCount, IReadOnlyCollection<ConsumerGroup> ConsumerGroups)
{
	/// <summary>
	/// Gets the name.
	/// </summary>
	public string Name { get; } = Name;

	/// <summary>
	/// Gets the number of partitions.
	/// </summary>
	public int PartitionCount { get; } = PartitionCount;

	/// <summary>
	/// Gets the consumer groups.
	/// </summary>
	public IReadOnlyCollection<ConsumerGroup> ConsumerGroups { get; } = ConsumerGroups;
}

/// <summary>
/// A consumer group of an event hub.
/// </summary>
/// <param name="Name">The name of the consumer group.</param>
[PublicAPI]
public record ConsumerGroup(string Name)
{
	/// <summary>
	/// Gets the name.
	/// </summary>
	public string Name { get; } = Name;
}

/// <summary>
/// The logging configuration of the emulator.
/// </summary>
/// <param name="Type">The type of the log.</param>
[PublicAPI]
public record LoggingConfig(string Type)
{
	/// <summary>
	/// Gets the type.
	/// </summary>
	public string Type { get; } = Type;
}

/// <summary>
/// The service configuration of the Azure Event Hubs emulator.
/// </summary>
[PublicAPI]
public sealed class EventHubsServiceConfiguration
{
	private readonly NamespaceConfig _namespaceConfig;

	private EventHubsServiceConfiguration(NamespaceConfig namespaceConfig)
	{
		_namespaceConfig = namespaceConfig;
	}

	/// <summary>
	/// Creates a configuration with one namespace and no event hub.
	/// </summary>
	/// <returns>The configuration.</returns>
	public static EventHubsServiceConfiguration Create()
	{
		var namespaceConfig = new NamespaceConfig("EventHub", "emulatorns1", Array.Empty<Entity>());
		return new EventHubsServiceConfiguration(namespaceConfig);
	}

	/// <summary>
	/// Adds an event hub. The consumer group <c>$Default</c> is left out, because the emulator creates it.
	/// </summary>
	/// <param name="name">The name of the event hub.</param>
	/// <param name="partitionCount">The number of partitions.</param>
	/// <param name="consumerGroupNames">The names of the consumer groups.</param>
	/// <returns>A new configuration that also holds the event hub.</returns>
	public EventHubsServiceConfiguration WithEntity(string name, int partitionCount, params string[] consumerGroupNames)
	{
		// Filter out the consumer group name `$default` because the `$default` group
		// is created automatically by the container image.
		var validConsumerGroupNames = consumerGroupNames.Where(consumerGroupName => !"$Default".Equals(consumerGroupName, StringComparison.OrdinalIgnoreCase)).ToList();
		return WithEntity(name, partitionCount, new ReadOnlyCollection<string>(validConsumerGroupNames));
	}

	/// <summary>
	/// Adds an event hub with the consumer groups as they are.
	/// </summary>
	/// <param name="name">The name of the event hub.</param>
	/// <param name="partitionCount">The number of partitions.</param>
	/// <param name="consumerGroupNames">The names of the consumer groups.</param>
	/// <returns>A new configuration that also holds the event hub.</returns>
	public EventHubsServiceConfiguration WithEntity(string name, int partitionCount, IEnumerable<string> consumerGroupNames)
	{
		var consumerGroups = new ReadOnlyCollection<ConsumerGroup>(consumerGroupNames.Select(consumerGroupName => new ConsumerGroup(consumerGroupName)).ToList());
		var entity = new Entity(name, partitionCount, consumerGroups);
		var entities = new ReadOnlyCollection<Entity>(_namespaceConfig.Entities.Append(entity).ToList());
		return new EventHubsServiceConfiguration(new NamespaceConfig(_namespaceConfig.Type, _namespaceConfig.Name, entities));
	}

	/// <summary>
	/// Checks the configuration against the usage quotas of the emulator.
	/// </summary>
	/// <returns><see langword="true" /> if the configuration is within the quotas.</returns>
	public bool Validate()
	{
		// The emulator provides the usage quotas as described at:
		// https://learn.microsoft.com/en-us/azure/event-hubs/overview-emulator#usage-quotas.
		Predicate<Entity> isValidEntity = entity => entity.PartitionCount > 0 && entity.PartitionCount <= 32 && entity.ConsumerGroups.Count <= 20;
		return _namespaceConfig.Entities.Count > 0 && _namespaceConfig.Entities.Count <= 10 && _namespaceConfig.Entities.All(entity => isValidEntity(entity));
	}

	/// <summary>
	/// Builds the content of the configuration file.
	/// </summary>
	/// <returns>The configuration as JSON.</returns>
	public string Build()
	{
		var rootConfiguration = new RootConfiguration(new UserConfig([_namespaceConfig], new LoggingConfig("file")));
		return JsonSerializer.Serialize(rootConfiguration);
	}
}
