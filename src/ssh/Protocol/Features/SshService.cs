// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// What a verb registers for an item: a service of the public contract of the item.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal readonly struct SshService
{
	private SshService(ServiceDescriptor descriptor, Action<IServiceProvider>? resolve)
	{
		Descriptor = descriptor;
		Resolve = resolve;
	}

	/// <summary>Gets the registration.</summary>
	/// <value>Unkeyed for the unnamed builder, keyed for a named one and for an item of one side only.</value>
	public ServiceDescriptor Descriptor { get; }

	/// <summary>Gets what makes a factory run at start.</summary>
	/// <value><see langword="null"/> for an instance.</value>
	public Action<IServiceProvider>? Resolve { get; }

	/// <summary>Registers an instance.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="domain">The service key, or <see langword="null"/> for none.</param>
	/// <param name="item">The instance. The container does not dispose it.</param>
	/// <returns>The registration.</returns>
	public static SshService Of<T>(object? domain, T item)
		where T : class =>
		new(domain is null ? ServiceDescriptor.Singleton(item) : ServiceDescriptor.KeyedSingleton(domain, item), null);

	/// <summary>Registers a factory, which runs once for the container.</summary>
	/// <typeparam name="T">The contract.</typeparam>
	/// <param name="domain">The service key, or <see langword="null"/> for none.</param>
	/// <param name="factory">The factory.</param>
	/// <param name="check">Looks at what the factory made.</param>
	/// <returns>The registration.</returns>
	public static SshService Of<T>(object? domain, Func<IServiceProvider, T> factory, Action<T> check)
		where T : class
	{
		T Make(IServiceProvider provider)
		{
			T item = factory(provider) ?? throw new InvalidOperationException($"A factory of {typeof(T).Name} made no item.");
			check(item);

			return item;
		}

		return domain is null
			? new(ServiceDescriptor.Singleton(typeof(T), Make), static provider => _ = provider.GetServices<T>())
			: new(ServiceDescriptor.KeyedSingleton(typeof(T), domain, (provider, _) => Make(provider)), provider => _ = provider.GetKeyedServices<T>(domain));
	}
}
