// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Validates <see cref="RestConfOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>Messages are fixed text: they name the member and never a value.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<RestConfOptions>.")]
internal sealed class RestConfOptionsValidator : IValidateOptions<RestConfOptions>
{
	private static readonly TimeSpan _maxRequestTimeout = TimeSpan.FromHours(1);

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, RestConfOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("RestConfOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];

		if (options.RootPath is { } path && !IsRootPath(path))
		{
			failures.Add($"{prefix}RootPath must be null or an absolute path that starts with one '/', without a scheme, host, query, fragment, dot segment, percent sign, backslash, space or control character.");
		}

		if (options.RequestTimeout <= TimeSpan.Zero || options.RequestTimeout > _maxRequestTimeout)
		{
			failures.Add($"{prefix}RequestTimeout must be more than zero and at most one hour.");
		}

		if (options.MaxResponseBytes is < 1 or > RestConfOptions.MAX_RESPONSE_BYTES_CEILING)
		{
			failures.Add($"{prefix}MaxResponseBytes must be from 1 to {RestConfOptions.MAX_RESPONSE_BYTES_CEILING}.");
		}

		if (!Enum.IsDefined(options.PreferredEncoding))
		{
			failures.Add($"{prefix}PreferredEncoding is not a defined value.");
		}

		if (options.ReadOnlyOperations.Any(static operation => !RestConfIntentText.IsOperation(operation)))
		{
			failures.Add($"{prefix}ReadOnlyOperations must hold only names of the form module:operation.");
		}

		if (options.DetectionModules.Any(static row => string.IsNullOrWhiteSpace(row.Key) || !IsDeviceType(row.Value)))
		{
			failures.Add($"{prefix}DetectionModules must map module names to device types: lower-case letters, digits and underscores, starting with a letter.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// A percent sign is refused whole: it covers encoded dot segments, slashes and controls, and malformed escapes.
	internal static bool IsRootPath(string path) =>
		path.StartsWith('/')
		&& !path.StartsWith("//", StringComparison.Ordinal)
		&& !path.Any(static character => character is '?' or '#' or '%' or '\\' || char.IsWhiteSpace(character) || char.IsControl(character))
		&& !path.Split('/').Any(static segment => segment is "." or "..");

	private static bool IsDeviceType(string? value) =>
		value is { Length: > 0 } && char.IsAsciiLetterLower(value[0]) && value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_');
}
