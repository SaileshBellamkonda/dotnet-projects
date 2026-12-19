// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The record a package keeps of the services that one item registered, so that the verb that removes the item takes out exactly those. Each item has a marker type of its own that derives from this class.
/// </summary>
/// <remarks>
/// <para>
/// A verb that adds the item records its registrations with <see cref="Record"/> and then registers the marker itself, under its own type (<c>services.AddSingleton(marker)</c>). <see cref="Find{TMarker}"/> reads the marker
/// back, and <see cref="Remove{TMarker}"/> takes out the recorded services and the marker.
/// </para>
/// <para>
/// It is abstract because a marker stands for one item: two items that shared a marker type could not be removed apart.
/// </para>
/// </remarks>
public abstract class FeatureRegistrations
{
	private readonly List<ServiceDescriptor> _descriptors = [];

	/// <summary>Finds the marker of an item in a service collection.</summary>
	/// <typeparam name="TMarker">The marker type of the item.</typeparam>
	/// <param name="services">The service collection.</param>
	/// <returns>The marker that is registered under <typeparamref name="TMarker"/>, or <see langword="null"/> when the item registered none.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static TMarker? Find<TMarker>(IServiceCollection services)
		where TMarker : FeatureRegistrations
	{
		ArgumentNullException.ThrowIfNull(services);

		return services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(TMarker))?.ImplementationInstance as TMarker;
	}

	/// <summary>Takes out what the item of <typeparamref name="TMarker"/> recorded, and its marker.</summary>
	/// <typeparam name="TMarker">The marker type of the item.</typeparam>
	/// <param name="services">The service collection.</param>
	/// <returns><see langword="true"/> when there was a marker; <see langword="false"/> when there was none and nothing changed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	public static bool Remove<TMarker>(IServiceCollection services)
		where TMarker : FeatureRegistrations
	{
		if (Find<TMarker>(services) is not FeatureRegistrations registrations)
		{
			return false;
		}

		foreach (ServiceDescriptor descriptor in registrations._descriptors)
		{
			_ = services.Remove(descriptor);
		}

		_ = services.Remove(services.First(static descriptor => descriptor.ServiceType == typeof(TMarker)));
		return true;
	}

	/// <summary>Runs registrations and records what they added, after what was recorded before.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="register">Registers services at the end of <paramref name="services"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="register"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The registrations that every package shares and registers once are not recorded, so that removing one item does not take them from another: the open generic services of the options and the
	/// <see cref="IStartupValidator"/>.
	/// </para>
	/// </remarks>
	public void Record(IServiceCollection services, Action<IServiceCollection> register)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(register);

		int start = services.Count;
		register(services);
		for (int index = start; index < services.Count; index++)
		{
			ServiceDescriptor descriptor = services[index];
			if (!descriptor.ServiceType.IsGenericTypeDefinition && descriptor.ServiceType != typeof(IStartupValidator))
			{
				_descriptors.Add(descriptor);
			}
		}
	}
}
