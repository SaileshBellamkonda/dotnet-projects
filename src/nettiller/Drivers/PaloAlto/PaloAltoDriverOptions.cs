// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// The settings of the PAN-OS driver that a host can change with <see cref="PaloAltoDriverExtensions.UpdatePaloAltoDriver"/>.
/// </summary>
/// <remarks>
/// The options of every call start from their defaults: a second call to the update verb replaces what the first one set.
/// </remarks>
public sealed class PaloAltoDriverOptions
{
	/// <summary>Gets or sets whether a send that commits and then fails discards the lines it staged.</summary>
	/// <value><see langword="true"/> by default.</value>
	/// <remarks><see cref="ConfigOptions.AutomaticRollback"/> says which sends it applies to, and turns it off for one send.</remarks>
	public bool AutomaticRollback { get; set; } = true;

	/// <summary>Gets or sets the key that the sessions of the driver send for Enter.</summary>
	/// <value><c>CR</c>, <c>LF</c> or <c>CRLF</c> (any case), or one or two carriage return or line feed characters, which are stored as the characters; <see langword="null"/> (the default) leaves the setting as it is.</value>
	/// <exception cref="ArgumentException">Thrown at assignment when the value is empty or is not one of those; the message never quotes the value.</exception>
	/// <remarks>
	/// It is the setting that <see cref="DriversBuilderExtensions.UpdateEnterSequence"/> makes for the driver, and the later of the two calls wins. A call that leaves it <see langword="null"/> does not clear what an earlier call set. The settings
	/// of a credential domain, a device and a connection win over it.
	/// </remarks>
	public string? EnterSequence
	{
		get;
		set => field = value is null ? null : EnterSequenceText.Parse(value, nameof(EnterSequence));
	}
}
