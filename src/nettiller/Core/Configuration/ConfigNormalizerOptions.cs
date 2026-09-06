// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Configures <see cref="ConfigNormalizer"/>: whether the built-in volatile-line patterns apply and which additional
/// patterns to drop, globally or per device type.
/// </summary>
/// <remarks>
/// <para>
/// Additional patterns are .NET regular expressions matched against one line at a time (without its line terminator and
/// trailing whitespace); a line that matches any of them is dropped. They run culture invariant, on the linear-time engine when the pattern allows it and otherwise with a match timeout.
/// Device types are platform keys such as <c>cisco_ios</c>, the same for every session protocol, and the comparison is case-insensitive.
/// </para>
/// </remarks>
public sealed class ConfigNormalizerOptions
{
	/// <summary>Gets or sets whether the built-in volatile-line patterns are applied.</summary>
	/// <value><see langword="true"/> (default) to drop the volatile lines the built-in patterns know.</value>
	public bool UseBuiltInPatterns { get; set; } = true;

	/// <summary>Gets the additional line patterns applied to every device type.</summary>
	/// <value>A list of regular expressions; never <see langword="null"/>.</value>
	public IList<string> AdditionalPatterns { get; } = new List<string>();

	/// <summary>Gets the additional line patterns applied to one device type, keyed by device type.</summary>
	/// <value>A case-insensitive dictionary of device type to regular expressions; never <see langword="null"/>.</value>
	public IDictionary<string, IList<string>> AdditionalPatternsByDeviceType { get; } =
		new Dictionary<string, IList<string>>(StringComparer.OrdinalIgnoreCase);
}
