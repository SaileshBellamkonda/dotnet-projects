// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The state-source seam is experimental; NetTiller.Core registers, validates and lists it itself.

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The order in which each platform tries the state sources, as data keyed by device type.
/// </summary>
/// <remarks>
/// <para>
/// One table lives in a service collection, found by looking for its instance among the descriptors, and is shared by every credential domain like the driver registry. A list belongs to one device type, compared ignoring
/// case; the last list set for a device type replaces the earlier one, so a host can override what a plugin set. The table holds names, not sources: a name that no registered source answers to is skipped when the list is
/// used, which is what lets a preference name a source of a plugin that is not installed.
/// </para>
/// <para>
/// <b>Lookup key.</b> A list is stored under the device type as it was set (white space trimmed, case ignored) and found by that exact key, whatever the session protocol of the call is. Aliases are not expanded:
/// a list set for a platform name does not apply to an alias of the platform, which would need the driver registry.
/// </para>
/// </remarks>
internal sealed class StateSourcePreferences
{
	private readonly Lock _gate = new();

	private readonly Dictionary<string, string[]> _lists = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Finds the table of a service collection, or creates and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The table of <paramref name="services"/>.</returns>
	internal static StateSourcePreferences For(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(StateSourcePreferences) && descriptor.ImplementationInstance is StateSourcePreferences existing)
			{
				return existing;
			}
		}

		StateSourcePreferences preferences = new();
		services.AddSingleton(preferences);
		services.TryAddSingleton(static provider => new StateSourceRegistry(provider.GetServices<IStateSource>(), provider.GetRequiredService<StateSourcePreferences>()));
		return preferences;
	}

	/// <summary>Sets the list of a device type.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="sourceNames">The names of the sources, most preferred first.</param>
	internal void Set(string deviceType, string[] sourceNames)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceType);
		ArgumentNullException.ThrowIfNull(sourceNames);

		lock (_gate)
		{
			_lists[deviceType.Trim()] = [.. sourceNames];
		}
	}

	/// <summary>Finds the list of a device type.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="sourceNames">The list, most preferred first, when the device type has one.</param>
	/// <returns><see langword="true"/> when a list is set for <paramref name="deviceType"/>.</returns>
	internal bool TryGet(string deviceType, [NotNullWhen(true)] out string[]? sourceNames)
	{
		ArgumentNullException.ThrowIfNull(deviceType);

		string key = deviceType.Trim();
		lock (_gate)
		{
			return _lists.TryGetValue(key, out sourceNames);
		}
	}
}
