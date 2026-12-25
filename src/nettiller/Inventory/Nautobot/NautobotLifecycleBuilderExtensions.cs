// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Inventory.Lifecycle;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Extension methods on the state scope that register the Nautobot lifecycle source.
/// </summary>
public static class NautobotLifecycleBuilderExtensions
{
	/// <summary>Registers the lifecycle source of one Nautobot server, which reads the Device Lifecycle app.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="configure">Sets the options of the server.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The source is already registered by its type: the verb was called before, or <c>AddLifecycleSource&lt;NautobotLifecycleSource&gt;</c> was.</exception>
	/// <remarks>The options are checked when the host starts. <c>RemoveLifecycleSource&lt;NautobotLifecycleSource&gt;</c> takes the source away. A second server is added as an instance with <c>AddLifecycleSource</c>.</remarks>
	public static IStateBuilder AddNautobotLifecycleSource(this IStateBuilder builder, Action<NautobotLifecycleOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		// The registration by type decides, so that the verb is free again after a removal and an instance of the type does not count.
		if (builder.Services.Any(IsRegisteredByType))
		{
			throw new InvalidOperationException("The Nautobot lifecycle source is already registered by its type. A second server is added as an instance with AddLifecycleSource.");
		}

		InventoryVerbOptions.Add(builder.Services, configure, new InventoryServerOptionsValidator<NautobotLifecycleOptions>(), IsRegisteredByType);
		return builder.AddLifecycleSource<NautobotLifecycleSource>();
	}

	private static bool IsRegisteredByType(ServiceDescriptor descriptor) =>
		!descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceLifecycleSource) && descriptor.ImplementationType == typeof(NautobotLifecycleSource);
}
