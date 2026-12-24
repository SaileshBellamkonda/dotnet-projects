// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The spellings of <see cref="NautobotInventoryOptions.CredentialDomainField"/>. Everything that depends on the spelling is here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NautobotCredentialDomainField
{
	private const string ROLE = "role";

	private const string LOCATION = "location";

	private const string TAG = "tag";

	private const string CUSTOM = "custom.";

	internal static bool IsValid(string field) =>
		field is ROLE or LOCATION or TAG
		|| (field.StartsWith(CUSTOM, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(field[CUSTOM.Length..]));
}
