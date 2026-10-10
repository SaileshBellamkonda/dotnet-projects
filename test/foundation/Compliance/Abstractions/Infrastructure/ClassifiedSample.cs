// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Members that carry the GoldBull classification attributes, so a test can read the attributes back through reflection.
/// </summary>
internal static class ClassifiedSample
{
	/// <summary>
	/// A property classified as a phone number.
	/// </summary>
	[PhoneNumberData]
	public static string Phone { get; } = string.Empty;

	/// <summary>
	/// A field classified as an email address.
	/// </summary>
	[EmailAddressData]
	public static readonly string Email = string.Empty;

	/// <summary>
	/// A method whose parameters are classified as an identifier and a webhook URL.
	/// </summary>
	/// <param name="id">The classified identifier.</param>
	/// <param name="webhook">The classified webhook URL.</param>
	/// <returns>The two values joined.</returns>
	public static string Send([IdentifierData] string id, [WebhookUrlData] string webhook) => id + webhook;
}
