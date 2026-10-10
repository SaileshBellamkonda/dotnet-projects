// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Unit tests of what <see cref="RedactorProvider.Default"/> writes for the recipient classifications the notification adapters log: phone numbers and email addresses.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultRedactionTests
{
	/// <summary>
	/// Verifies the mask of a phone number: the last four characters of a longer number stay visible, a number of four characters or fewer is masked completely, and
	/// <see langword="null"/> stays <see langword="null"/>.
	/// </summary>
	/// <param name="phoneNumber">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("+12025551234", "********1234")] // Longer than four characters
	[InlineData("1234", "****")] // Exactly four characters
	[InlineData("123", "***")] // Fewer than four characters
	[InlineData(null, null)] // No value
	public void Redact_WithAPhoneNumber_MasksItForTheLog(string? phoneNumber, string? expected)
	{
		// Act
		string? redacted = RedactorProvider.Default.Redact(Taxonomy.PhoneNumber, phoneNumber);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies the mask of an email address: the first character and the domain stay visible, a value without an at sign is masked completely, and
	/// <see langword="null"/> stays <see langword="null"/>.
	/// </summary>
	/// <param name="emailAddress">The value to redact.</param>
	/// <param name="expected">The expected redacted value.</param>
	[Theory]
	[InlineData("jsmith@example.com", "j*****@example.com")] // Ordinary address
	[InlineData("notanemail", "**********")] // No at sign
	[InlineData(null, null)] // No value
	public void Redact_WithAnEmailAddress_MasksItForTheLog(string? emailAddress, string? expected)
	{
		// Act
		string? redacted = RedactorProvider.Default.Redact(Taxonomy.EmailAddress, emailAddress);

		// Assert
		Assert.Equal(expected, redacted);
	}
}
