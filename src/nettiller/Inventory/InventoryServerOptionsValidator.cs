// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Checks the options of a source that has no setting beyond those of the server it reads.
/// </summary>
/// <typeparam name="TOptions">The options of the source.</typeparam>
/// <remarks>The host runs it at start, and the constructor of a source runs it too, so that a source added as an instance is checked all the same.</remarks>
public sealed class InventoryServerOptionsValidator<TOptions> : IValidateOptions<TOptions>
	where TOptions : InventoryServerOptions
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, TOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		options.CheckServerSettings(failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	/// <summary>Returns the options when they pass.</summary>
	/// <param name="options">The options.</param>
	/// <returns><paramref name="options"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">A setting is wrong.</exception>
	public TOptions Checked(TOptions options)
	{
		ValidateOptionsResult result = Validate(Options.DefaultName, options);

		return result.Failed
			? throw new OptionsValidationException(Options.DefaultName, typeof(TOptions), result.Failures)
			: options;
	}
}
