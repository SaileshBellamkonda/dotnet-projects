// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Validates <see cref="TelnetOptions"/> and reports every problem at once.
/// </summary>
/// <remarks>
/// <para>
/// Messages are fixed text: they name the member and never a value. The container runs the validator whenever it creates the options of a credential domain, which for a domain that selected Telnet is when the client of the domain is
/// first resolved, because the descriptor of the protocol carries <see cref="TelnetOptions.DefaultPort"/>.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<TelnetOptions>.")]
internal sealed class TelnetOptionsValidator : IValidateOptions<TelnetOptions>
{
	private const int MIN_PORT = 1;

	private const int MAX_PORT = 65535;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, TelnetOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("TelnetOptions instance is null.");
		}

		string prefix = string.IsNullOrEmpty(name) || string.Equals(name, Options.DefaultName, StringComparison.Ordinal)
			? string.Empty
			: $"[{name}] ";
		List<string> failures = [];

		if (options.DefaultPort is < MIN_PORT or > MAX_PORT)
		{
			failures.Add($"{prefix}DefaultPort must be from {MIN_PORT} to {MAX_PORT}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
