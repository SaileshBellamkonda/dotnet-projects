// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Extension methods on the state scope that register the Nautobot inventory source.
/// </summary>
public static class NautobotInventoryBuilderExtensions
{
	/// <summary>Registers the inventory source of one Nautobot server.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="configure">Sets the options of the server.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The source is already registered by its type: the verb was called before, or <c>AddInventorySource&lt;NautobotInventorySource&gt;</c> was.</exception>
	/// <remarks>The options are checked when the host starts. <c>RemoveInventorySource&lt;NautobotInventorySource&gt;</c> takes the source away. A second server is added as an instance with <c>AddInventorySource</c>.</remarks>
	public static IStateBuilder AddNautobotInventorySource(this IStateBuilder builder, Action<NautobotInventoryOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(configure);

		// The registration by type decides, so that the verb is free again after a removal and an instance of the type does not count.
		if (builder.Services.Any(IsRegisteredByType))
		{
			throw new InvalidOperationException("The Nautobot inventory source is already registered by its type. A second server is added as an instance with AddInventorySource.");
		}

		AddNautobotOptions(builder.Services, configure);
		_ = builder.AddInventorySource<NautobotInventorySource>();

		// The call above takes an instance of the type for a registration of the type and adds nothing next to it.
		if (!builder.Services.Any(IsRegisteredByType))
		{
			_ = builder.Services.AddSingleton<IDeviceInventorySource, NautobotInventorySource>();
		}

		return builder;
	}

	// The options of the verb: the host fails at start on a wrong setting of a source that it still has.
	internal static void AddNautobotOptions(IServiceCollection services, Action<NautobotInventoryOptions> configure) =>
		InventoryVerbOptions.Add(services, configure, new NautobotInventoryOptionsValidator(), IsRegisteredByType);

	private static bool IsRegisteredByType(ServiceDescriptor descriptor) =>
		!descriptor.IsKeyedService && descriptor.ServiceType == typeof(IDeviceInventorySource) && descriptor.ImplementationType == typeof(NautobotInventorySource);
}
