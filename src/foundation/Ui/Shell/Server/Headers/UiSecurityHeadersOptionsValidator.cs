// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server.Headers;

/// <summary>
/// Stops the host while it starts when <see cref="UiSecurityHeadersOptions"/> cannot be used.
/// </summary>
internal sealed class UiSecurityHeadersOptionsValidator : IValidateOptions<UiSecurityHeadersOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, UiSecurityHeadersOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		return options.Validate() is { } failure ? ValidateOptionsResult.Fail(failure) : ValidateOptionsResult.Success;
	}
}
