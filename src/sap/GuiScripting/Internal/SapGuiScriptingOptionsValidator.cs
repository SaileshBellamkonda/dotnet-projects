// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Validates <see cref="SapGuiScriptingOptions"/> when the host starts.
/// </summary>
/// <remarks>
/// <para>
/// The supported range may be narrowed but never widened beyond <see cref="SapGuiScriptingOptions.ValidatedRange"/>, and the timing values must be positive and
/// consistent. Registering the validator with <c>ValidateOnStart()</c> turns a bad configuration into a startup failure.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as IValidateOptions<SapGuiScriptingOptions>.")]
internal sealed class SapGuiScriptingOptionsValidator : IValidateOptions<SapGuiScriptingOptions>
{
	private const int MAX_CALL_REJECTED_RETRIES = 100;

	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, SapGuiScriptingOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("SapGuiScriptingOptions instance is null.");
		}

		List<string> failures = [];
		SapGuiVersionRange range = options.SupportedVersions;
		SapGuiVersionRange validated = SapGuiScriptingOptions.ValidatedRange;
		if (range.Minimum > range.Maximum)
		{
			failures.Add($"SupportedVersions minimum {range.Minimum} exceeds its maximum {range.Maximum}.");
		}
		else if (range.Minimum < validated.Minimum || range.Maximum > validated.Maximum)
		{
			failures.Add($"SupportedVersions {range} must lie within the validated releases {validated}.");
		}

		if (options.ConnectTimeout < TimeSpan.Zero)
		{
			failures.Add("ConnectTimeout must not be negative.");
		}

		if (options.DefaultTimeout <= TimeSpan.Zero)
		{
			failures.Add("DefaultTimeout must be positive.");
		}

		if (options.PollInterval <= TimeSpan.Zero)
		{
			failures.Add("PollInterval must be positive.");
		}
		else if (options.PollInterval > options.DefaultTimeout)
		{
			failures.Add("PollInterval must not exceed DefaultTimeout.");
		}

		if (options.CallRejectedRetryCount is < 0 or > MAX_CALL_REJECTED_RETRIES)
		{
			failures.Add($"CallRejectedRetryCount must be between 0 and {MAX_CALL_REJECTED_RETRIES}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
