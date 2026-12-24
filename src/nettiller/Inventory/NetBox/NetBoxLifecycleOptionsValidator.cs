// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Checks <see cref="NetBoxLifecycleOptions"/>.
/// </summary>
/// <remarks>The host runs it at start, and the constructor of the source runs it too, so that a source added as an instance is checked all the same.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "Dependency injection creates it as the IValidateOptions of NetBoxLifecycleOptions.")]
internal sealed class NetBoxLifecycleOptionsValidator : IValidateOptions<NetBoxLifecycleOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetBoxLifecycleOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		NetBoxConnectionRules.Check(options, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	/// <summary>Returns the options when they pass.</summary>
	/// <param name="options">The options.</param>
	/// <returns><paramref name="options"/>.</returns>
	/// <exception cref="OptionsValidationException">Thrown when a setting is wrong.</exception>
	internal static NetBoxLifecycleOptions Checked(NetBoxLifecycleOptions options)
	{
		ValidateOptionsResult result = new NetBoxLifecycleOptionsValidator().Validate(Options.DefaultName, options);

		return result.Failed
			? throw new OptionsValidationException(Options.DefaultName, typeof(NetBoxLifecycleOptions), result.Failures)
			: options;
	}
}
