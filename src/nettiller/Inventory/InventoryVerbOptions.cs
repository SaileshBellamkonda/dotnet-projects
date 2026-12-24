// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The options that a builder verb registers for the one source it adds by type.
/// </summary>
public static class InventoryVerbOptions
{
	/// <summary>Registers what sets the options of a source and what checks them when the host starts.</summary>
	/// <typeparam name="TOptions">The options of the source.</typeparam>
	/// <param name="services">The services of the host.</param>
	/// <param name="configure">Sets the options.</param>
	/// <param name="validator">Checks them. It is run while the source is registered only.</param>
	/// <param name="isSource">Tells whether a registration is the source that the options belong to.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// What an earlier call set for <typeparamref name="TOptions"/>, for a source that has been removed since, is taken away first: applied again, the new address could get the old token. What the
	/// host configured itself stays. A source that was removed is not checked, so its settings cannot stop the host; a source made by hand has to check its options itself.
	/// </para>
	/// </remarks>
	public static void Add<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
		IServiceCollection services, Action<TOptions> configure, IValidateOptions<TOptions> validator, Func<ServiceDescriptor, bool> isSource)
		where TOptions : class
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configure);
		ArgumentNullException.ThrowIfNull(validator);
		ArgumentNullException.ThrowIfNull(isSource);

		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (!services[index].IsKeyedService && services[index].ImplementationInstance is VerbConfiguration<TOptions> or VerbValidation<TOptions>)
			{
				services.RemoveAt(index);
			}
		}

		_ = services.AddSingleton<IConfigureOptions<TOptions>>(new VerbConfiguration<TOptions>(configure));
		_ = services.AddOptions<TOptions>().ValidateOnStart();
		_ = services.AddSingleton<IValidateOptions<TOptions>>(new VerbValidation<TOptions>(services, validator, isSource));
	}

	// A type of its own, so that the verb can find what it set.
	private sealed class VerbConfiguration<TOptions>(Action<TOptions> configure) : ConfigureNamedOptions<TOptions>(Options.DefaultName, configure)
		where TOptions : class;

	// The removal of a source leaves its options registered, so the check looks whether the source is still there.
	private sealed class VerbValidation<TOptions>(IServiceCollection services, IValidateOptions<TOptions> validator, Func<ServiceDescriptor, bool> isSource)
		: IValidateOptions<TOptions>
		where TOptions : class
	{
		public ValidateOptionsResult Validate(string? name, TOptions options) =>
			services.Any(isSource) ? validator.Validate(name, options) : ValidateOptionsResult.Skip;
	}
}
