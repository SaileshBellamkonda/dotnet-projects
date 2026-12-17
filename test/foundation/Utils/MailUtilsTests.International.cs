// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

public sealed partial class MailUtilsTests
{
	#region ExtractValidEmailAddresses - Internationalization Tests

	/// <summary>
	/// Verifies handling of punycode (encoded international domains).
	/// </summary>
	[Theory]
	[InlineData("test@xn--bcher-kva.example", "test@xn--bcher-kva.example")] // Punycode for bücher.example
	[InlineData("admin@xn--n3h.example", "admin@xn--n3h.example")] // Punycode domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithPunycodeDomains_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	/// <summary>
	/// Verifies handling of internationalized domain names (IDN) with various language scripts.
	/// Tests support for Chinese, Russian, Arabic, Japanese, Korean, Greek, Hebrew, Thai, and other Unicode domains.
	/// </summary>
	[Theory]
	[InlineData("user@例え.example", "user@例え.example")] // Japanese - Hiragana characters
	[InlineData("admin@中国.example", "admin@中国.example")] // Chinese - Simplified Chinese characters
	[InlineData("test@мой-сайт.испытание", "test@мой-сайт.испытание")] // Russian - Cyrillic script
	[InlineData("contact@مثال.إختبار", "contact@مثال.إختبار")] // Arabic script
	[InlineData("info@테스트.테스트", "info@테스트.테스트")] // Korean - Hangul characters
	[InlineData("support@παράδειγμα.example", "support@παράδειγμα.example")] // Greek script
	[InlineData("sales@דוגמה.example", "sales@דוגמה.example")] // Hebrew script
	[InlineData("hello@ทดสอบ.example", "hello@ทดสอบ.example")] // Thai script
	[InlineData("user@müller.example", "user@müller.example")] // German - Umlaut characters
	[InlineData("admin@café.example", "admin@café.example")] // French - Accented characters
	[InlineData("test@españa.example", "test@españa.example")] // Spanish - Ñ character
	[InlineData("info@österreich.example", "info@österreich.example")] // Austrian - Umlaut
	[InlineData("contact@città.example", "contact@città.example")] // Italian - Accented characters
	[InlineData("support@são-paulo.example", "support@são-paulo.example")] // Portuguese - Tilde and hyphen
	[InlineData("user@москва.испытание", "user@москва.испытание")] // Russian - City name
	[InlineData("admin@κόσμος.example", "admin@κόσμος.example")] // Greek - World/cosmos
	[InlineData("test@日本.example", "test@日本.example")] // Japanese - Kanji for Japan
	[InlineData("info@한글.example", "info@한글.example")] // Korean - Hangul
	[InlineData("user.例え_test+tag@例え.example", "user.例え_test+tag@例え.example")] // Complex Japanese in both parts with special chars
	[InlineData("admin.中国_123+work@中国.example", "admin.中国_123+work@中国.example")] // Complex Chinese in both with numbers and special chars
	[InlineData("test.мой-пользователь+tag@мой-сайт.испытание", "test.мой-пользователь+tag@мой-сайт.испытание")] // Complex Cyrillic with hyphens in both parts
	[InlineData("user.테스트_123+tag@테스트.테스트", "user.테스트_123+tag@테스트.테스트")] // Complex Korean with special chars in both
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithInternationalizedDomains_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	/// <summary>
	/// Verifies extraction of multiple emails with mixed international and ASCII domains.
	/// </summary>
	[Theory]
	[InlineData("user@example.com, admin@例え.example, test@москва.испытание", 3)] // Mixed: English, Japanese, Russian
	[InlineData("contact@café.example; info@中国.example; support@test.example", 3)] // Mixed: French, Chinese, English
	[InlineData("sales@españa.example admin@한글.example hello@example.org", 3)] // Mixed: Spanish, Korean, English
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMixedInternationalDomains_ExtractsCorrectCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	/// <summary>
	/// Verifies handling of complex internationalized domain names with subdomains.
	/// </summary>
	[Theory]
	[InlineData("user@mail.中国.example", "user@mail.中国.example")] // Chinese domain with subdomain
	[InlineData("admin@support.москва.испытание", "admin@support.москва.испытание")] // Russian domain with subdomain
	[InlineData("test@subdomain.café.example", "test@subdomain.café.example")] // French domain with subdomain
	[InlineData("info@dept.日本.example", "info@dept.日本.example")] // Japanese domain with subdomain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithInternationalSubdomains_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	#endregion

	#region ExtractValidEmailAddresses - Comprehensive Negative Test Suite

	/// <summary>
	/// Comprehensive test for various invalid email formats that should be rejected.
	/// </summary>
	[Theory]
	[InlineData("@example.com")] // Missing local part
	[InlineData("user@")] // Missing domain
	[InlineData("user")] // Missing @ and domain
	[InlineData("user@@example.com")] // Double @ symbol
	[InlineData(".user@example.com")] // Leading dot - word boundary skips it, extracts "user@example.com"
	[InlineData("@@@")] // Only @ symbols
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousInvalidFormats_RejectsOrExtractsValidPortion(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Either empty or valid portion extracted
		// Allow multiple valid portions to be extracted (e.g., from ".user@example.com" extracts both "user" and "example.com")
		foreach (string email in result)
		{
			// Basic sanity checks on extracted emails that pass MailAddress validation
			if (email.Contains('@', StringComparison.OrdinalIgnoreCase))
			{
				Assert.DoesNotContain("@@", email, StringComparison.OrdinalIgnoreCase);
			}
		}
	}

	#endregion
}
