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
	// The host fails at start on a wrong setting of a source that it still has. What an earlier call of the verb set, for a source that has been removed
	// since, is taken away first: applied again, the new address could get the old token. What the host configured itself stays.
	internal static void Add<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
		IServiceCollection services, Action<TOptions> configure, IValidateOptions<TOptions> validator, Func<ServiceDescriptor, bool> isSource)
		where TOptions : class
	{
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

	// The removal of a source leaves its options registered, so the check looks whether the source is still there. A source made by hand checks itself.
	private sealed class VerbValidation<TOptions>(IServiceCollection services, IValidateOptions<TOptions> validator, Func<ServiceDescriptor, bool> isSource)
		: IValidateOptions<TOptions>
		where TOptions : class
	{
		public ValidateOptionsResult Validate(string? name, TOptions options) =>
			services.Any(isSource) ? validator.Validate(name, options) : ValidateOptionsResult.Skip;
	}
}
