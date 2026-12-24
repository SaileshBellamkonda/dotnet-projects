// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Checks <see cref="NautobotInventoryOptions"/>. Every message is fixed text that names settings and quotes no value, because it reaches logs.
/// </summary>
/// <remarks>The host runs it at start, and the constructor of the source runs it too, so that a source added as an instance is checked all the same.</remarks>
internal sealed class NautobotInventoryOptionsValidator : IValidateOptions<NautobotInventoryOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NautobotInventoryOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		options.CheckServerSettings(failures);
		CheckFilters(options.Filters, failures);
		options.CheckDeviceSettings(failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	/// <summary>Returns the options when they pass.</summary>
	/// <param name="options">The options.</param>
	/// <returns><paramref name="options"/>.</returns>
	/// <exception cref="OptionsValidationException">Thrown when a setting is wrong.</exception>
	internal static NautobotInventoryOptions Checked(NautobotInventoryOptions options)
	{
		ValidateOptionsResult result = new NautobotInventoryOptionsValidator().Validate(Options.DefaultName, options);

		return result.Failed
			? throw new OptionsValidationException(Options.DefaultName, typeof(NautobotInventoryOptions), result.Failures)
			: options;
	}

	private static void CheckFilters(NautobotDeviceFilters filters, List<string> failures)
	{
		if (HasBlank(filters.Locations) || HasBlank(filters.Roles) || HasBlank(filters.Tags) || HasBlank(filters.Platforms) || HasBlank(filters.Statuses))
		{
			failures.Add("Filters must hold no blank value.");
		}
	}

	private static bool HasBlank(IEnumerable<string> values) => values.Any(string.IsNullOrWhiteSpace);
}
