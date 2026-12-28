#nullable enable

using System.Collections.Generic;

using GoldBull.Berth.Compose;

namespace GoldBull.Berth.Tests.Compose;

/// <summary>
/// Services with nothing but what a test sets.
/// </summary>
internal static class ComposeServices
{
	public static ComposeService Service(string name, ComposePlatform platform = ComposePlatform.Linux) => new()
	{
		Name = name,
		Image = "image",
		Platform = platform,
		Environment = new Dictionary<string, string>(),
		Ports = [],
		Expose = [],
		Mounts = [],
		Networks = new Dictionary<string, IReadOnlyList<string>> { ["default"] = [] },
		DependsOn = new Dictionary<string, ComposeDependency>(),
		Labels = new Dictionary<string, string>(),
		AddedCapabilities = [],
		TemporaryFileSystems = [],
	};

	public static ComposeService DependsOn(this ComposeService service, string name, ComposeCondition condition = ComposeCondition.Started, bool required = true)
		=> service with { DependsOn = new Dictionary<string, ComposeDependency> { [name] = new ComposeDependency(condition, required) } };

	public static ComposeProject Project(params ComposeService[] services)
	{
		Dictionary<string, ComposeService> named = [];

		foreach (ComposeService service in services)
		{
			named.Add(service.Name, service);
		}

		return new ComposeProject(
			"p",
			named,
			new Dictionary<string, ComposeResource> { ["default"] = Resource("p_default") },
			new Dictionary<string, ComposeResource> { ["data"] = Resource("p_data") });
	}

	private static ComposeResource Resource(string name)
		=> new(name, false, null, new Dictionary<string, string>(), new Dictionary<string, string>());
}
