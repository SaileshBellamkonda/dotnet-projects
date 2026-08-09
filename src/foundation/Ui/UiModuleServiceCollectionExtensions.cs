// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Registers the modules of a user interface.
/// </summary>
/// <remarks>
/// <para>
/// A shell, whichever it is, resolves every registered <see cref="UiModule"/> to build its navigation and its routes.
/// </para>
/// </remarks>
public static class UiModuleServiceCollectionExtensions
{
	/// <summary>
	/// Adds one module to the user interface.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="module">The module to add.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="module"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The type of a header item of <paramref name="module"/> is not a concrete component: it does not implement <see cref="Microsoft.AspNetCore.Components.IComponent"/>, or it is abstract, an interface or an open generic type.</exception>
	/// <exception cref="InvalidOperationException">A module with the same <see cref="UiModule.Id"/> is already registered.</exception>
	/// <remarks>
	/// The identifier ties a module to its permission provider, so two modules cannot share one. It also adds the default
	/// store of user preferences (see <see cref="UiPreferencesServiceCollectionExtensions.AddUiPreferences"/>), which a
	/// store of the host replaces.
	/// </remarks>
	public static IServiceCollection AddUiModule(this IServiceCollection services, UiModule module)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(module);

		foreach (UiHeaderItem item in module.HeaderItems)
		{
			Type type = item.Component;

			if (!typeof(Microsoft.AspNetCore.Components.IComponent).IsAssignableFrom(type) || type.IsAbstract || type.IsInterface || type.ContainsGenericParameters)
			{
				throw new ArgumentException(
					$"The header item '{type.Name}' of the UI module '{module.Id}' is not a concrete component: its type must implement IComponent and be neither abstract, an interface nor an open generic type.",
					nameof(module));
			}
		}

		if (services.Any(descriptor => !descriptor.IsKeyedService
			&& descriptor.ImplementationInstance is UiModule registered
			&& string.Equals(registered.Id, module.Id, StringComparison.Ordinal)))
		{
			throw new InvalidOperationException($"A UI module with the id '{module.Id}' is already registered.");
		}

		return services.AddUiPreferences().AddSingleton(module);
	}
}
