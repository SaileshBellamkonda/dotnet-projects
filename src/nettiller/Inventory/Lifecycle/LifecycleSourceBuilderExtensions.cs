// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// Extension methods on the state scope that register lifecycle sources and take them away again.
/// </summary>
public static class LifecycleSourceBuilderExtensions
{
	/// <summary>Registers a lifecycle source.</summary>
	/// <typeparam name="TSource">The source; it is created by the container as a singleton, so it must be safe for concurrent calls.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static IStateBuilder AddLifecycleSource<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceLifecycleSource =>
		throw new NotImplementedException();

	/// <summary>Registers a lifecycle source that was created by the caller.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The source; it is used as a singleton, so it must be safe for concurrent calls.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static IStateBuilder AddLifecycleSource(this IStateBuilder builder, IDeviceLifecycleSource source) => throw new NotImplementedException();

	/// <summary>Removes a lifecycle source that was registered by type.</summary>
	/// <typeparam name="TSource">The source implementation.</typeparam>
	/// <param name="builder">The state scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static IStateBuilder RemoveLifecycleSource<TSource>(this IStateBuilder builder)
		where TSource : class, IDeviceLifecycleSource =>
		throw new NotImplementedException();

	/// <summary>Removes a lifecycle source that was registered as an instance.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="source">The instance that was registered.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static IStateBuilder RemoveLifecycleSource(this IStateBuilder builder, IDeviceLifecycleSource source) => throw new NotImplementedException();
}
