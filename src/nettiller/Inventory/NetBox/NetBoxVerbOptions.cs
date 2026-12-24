// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The options that a verb of this package registers for its source.
/// </summary>
internal static class NetBoxVerbOptions
{
	// The host fails at start on a wrong setting. What an earlier call of the verb set, for a source that has been removed since, is taken away
	// first: applied again, the new address could get the old token. What the host configured itself stays.
	internal static void Add<
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions,
		[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TValidator>(IServiceCollection services, Action<TOptions> configure)
		where TOptions : class
		where TValidator : class, IValidateOptions<TOptions>
	{
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (!services[index].IsKeyedService && services[index].ImplementationInstance is VerbConfiguration<TOptions>)
			{
				services.RemoveAt(index);
			}
		}

		_ = services.AddSingleton<IConfigureOptions<TOptions>>(new VerbConfiguration<TOptions>(configure));
		_ = services.AddOptions<TOptions>().ValidateOnStart();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TOptions>, TValidator>());
	}

	// A type of its own, so that the verb can find what it set.
	private sealed class VerbConfiguration<TOptions>(Action<TOptions> configure) : ConfigureNamedOptions<TOptions>(Options.DefaultName, configure)
		where TOptions : class;
}
