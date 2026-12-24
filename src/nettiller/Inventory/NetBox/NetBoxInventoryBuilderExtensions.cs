// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Extension methods on the state scope that register the NetBox inventory source.
/// </summary>
public static class NetBoxInventoryBuilderExtensions
{
	/// <summary>Registers the inventory source of one NetBox server.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="configure">Sets the options of the server.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The source is already registered by its type: the verb was called before, or <c>AddInventorySource&lt;NetBoxInventorySource&gt;</c> was.</exception>
	/// <remarks>The options are checked when the host starts. <c>RemoveInventorySource&lt;NetBoxInventorySource&gt;</c> takes the source away. A second server is added as an instance with <c>AddInventorySource</c>.</remarks>
	public static IStateBuilder AddNetBoxInventorySource(this IStateBuilder builder, Action<NetBoxInventoryOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		// The registration by type decides, so that the verb is free again after a removal and an instance of the type does not count.
		if (builder.Services.Any(IsRegisteredByType))
		{
			throw new InvalidOperationException("The NetBox inventory source is already registered by its type. A second server is added as an instance with AddInventorySource.");
		}

		AddNetBoxOptions(builder.Services, configure);
		_ = builder.AddInventorySource<NetBoxInventorySource>();

		// The call above takes an instance of the type for a registration of the type and adds nothing next to it.
		if (!builder.Services.Any(IsRegisteredByType))
		{
			_ = builder.Services.AddSingleton<IDeviceInventorySource, NetBoxInventorySource>();
		}

		return builder;
	}

	// The options of the verb: the host fails at start on a wrong setting.
	internal static void AddNetBoxOptions(IServiceCollection services, Action<NetBoxInventoryOptions> configure)
	{
		// What an earlier call set, for a source that has been removed since, must not reach the new one: the new address could get the old token.
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (!services[index].IsKeyedService && services[index].ImplementationInstance is VerbConfiguration)
			{
				services.RemoveAt(index);
			}
		}

		_ = services.AddSingleton<IConfigureOptions<NetBoxInventoryOptions>>(new VerbConfiguration(configure));
		_ = services.AddOptions<NetBoxInventoryOptions>().ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetBoxInventoryOptions>, NetBoxInventoryOptionsValidator>());
	}

	private static bool IsRegisteredByType(ServiceDescriptor descriptor) =>
		!descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceInventorySource) && descriptor.ImplementationType == typeof(NetBoxInventorySource);

	// A type of its own, so that the verb can find what it set and leave what the host set.
	private sealed class VerbConfiguration(Action<NetBoxInventoryOptions> configure) : ConfigureNamedOptions<NetBoxInventoryOptions>(Options.DefaultName, configure);
}
