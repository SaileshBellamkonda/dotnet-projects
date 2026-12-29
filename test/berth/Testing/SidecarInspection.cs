#nullable enable

using System.Reflection;

using GoldBull.Berth.Containers;
using GoldBull.Berth.Networks;

namespace GoldBull.Berth.Testing;

/// <summary>
/// Reads what a container or a network was built with, so that a test can see a sidecar without starting it.
/// </summary>
[PublicAPI]
public static class SidecarInspection
{
	public static IContainerConfiguration ConfigurationOf(IContainer container)
		=> (IContainerConfiguration)Field(typeof(DockerContainer), container, "_configuration");

	public static INetworkConfiguration ConfigurationOf(INetwork network)
	{
		ArgumentNullException.ThrowIfNull(network);
		return (INetworkConfiguration)Field(network.GetType(), network, "_configuration");
	}

	/// <summary>
	/// Gets the name of the runtime that a container was built for.
	/// </summary>
	public static string RuntimeOf(IContainer container)
	{
		var runtime = Field(typeof(DockerContainer), container, "_runtime");
		return (string)runtime.GetType().GetProperty("Name")!.GetValue(runtime)!;
	}

	private static object Field(Type type, object instance, string name)
		=> type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
}
