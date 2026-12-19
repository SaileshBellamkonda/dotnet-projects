// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

#pragma warning disable GBNP0003 // the validator of the experimental redaction options
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container as an IValidateOptions<PayloadRedactionOptions>.")]
internal sealed class PayloadRedactionOptionsValidator : IValidateOptions<PayloadRedactionOptions>
{
	private const int MAX_NAMES = 256;

	private const int MAX_NAME_LENGTH = 64;

	public ValidateOptionsResult Validate(string? name, PayloadRedactionOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		string prefix = string.IsNullOrEmpty(name) ? string.Empty : $"[{name}] ";
		List<string> failures = [];
		if (options.RedactedNames.Count > MAX_NAMES)
		{
			failures.Add($"{prefix}PayloadRedaction:RedactedNames holds more than {MAX_NAMES} names.");
		}

		for (int index = 0; index < options.RedactedNames.Count; index++)
		{
			string entry = options.RedactedNames[index];
			if (string.IsNullOrWhiteSpace(entry) || entry.Length > MAX_NAME_LENGTH || entry.Any(char.IsControl))
			{
				failures.Add($"{prefix}PayloadRedaction:RedactedNames[{index}] must not be blank, longer than {MAX_NAME_LENGTH} characters or hold a control character.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
#pragma warning restore GBNP0003
