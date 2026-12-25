// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Inventory.Lifecycle;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Extension methods on the state scope that register the NetBox lifecycle source.
/// </summary>
public static class NetBoxLifecycleBuilderExtensions
{
	/// <summary>Registers the lifecycle source of one NetBox server, which reads the netbox-lifecycle plugin.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="configure">Sets the options of the server.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The source is already registered by its type: the verb was called before, or <c>AddLifecycleSource&lt;NetBoxLifecycleSource&gt;</c> was.</exception>
	/// <remarks>The options are checked when the host starts. <c>RemoveLifecycleSource&lt;NetBoxLifecycleSource&gt;</c> takes the source away. A second server is added as an instance with <c>AddLifecycleSource</c>.</remarks>
	public static IStateBuilder AddNetBoxLifecycleSource(this IStateBuilder builder, Action<NetBoxLifecycleOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		// The registration by type decides, so that the verb is free again after a removal and an instance of the type does not count.
		if (builder.Services.Any(IsRegisteredByType))
		{
			throw new InvalidOperationException("The NetBox lifecycle source is already registered by its type. A second server is added as an instance with AddLifecycleSource.");
		}

		InventoryVerbOptions.Add(builder.Services, configure, new InventoryServerOptionsValidator<NetBoxLifecycleOptions>(), IsRegisteredByType);
		return builder.AddLifecycleSource<NetBoxLifecycleSource>();
	}

	private static bool IsRegisteredByType(ServiceDescriptor descriptor) =>
		!descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceLifecycleSource) && descriptor.ImplementationType == typeof(NetBoxLifecycleSource);
}
