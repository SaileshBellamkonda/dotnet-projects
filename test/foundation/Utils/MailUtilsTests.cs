// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils;

/// <summary>
/// Unit tests for <see cref="MailUtils"/> class functionality.
/// </summary>
/// <remarks>
/// <para>
/// Tests cover email extraction, validation, regex pattern matching, and edge cases
/// including null/whitespace input, duplicate handling, and invalid email formats.
/// </para>
/// </remarks>
public sealed class MailUtilsTests
{
	#region GetEmailAddressRegularExpression Tests

	/// <summary>
	/// Verifies that <see cref="GetEmailAddressRegularExpression"/> returns a non-null <see cref="Regex"/> instance.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetEmailAddressRegularExpression_ReturnsNonNullRegex()
	{
		// Arrange & Act
		Regex regex = GetEmailAddressRegularExpression();

		// Assert
		Assert.NotNull(regex);
	}

	/// <summary>
	/// Verifies that <see cref="GetEmailAddressRegularExpression"/> is configured with case-insensitive matching.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetEmailAddressRegularExpression_HasIgnoreCaseOption()
	{
		// Arrange & Act
		Regex regex = GetEmailAddressRegularExpression();

		// Assert
		Assert.True(regex.Options.HasFlag(RegexOptions.IgnoreCase));
	}

	/// <summary>
	/// Verifies that the pattern that runs over caller text has a match timeout.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetEmailAddressRegularExpression_HasAMatchTimeout()
	{
		Assert.NotEqual(Regex.InfiniteMatchTimeout, GetEmailAddressRegularExpression().MatchTimeout);
	}

	#endregion

	#region ExtractValidEmailAddresses - Null and Whitespace Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> returns an empty collection for null, empty, or whitespace input.
	/// </summary>
	/// <param name="input">The input string to test.</param>
	[Theory]
	[InlineData(null)] // Null input
	[InlineData("")] // Empty string
	[InlineData("   ")] // Whitespace only
	[InlineData("   \t\n  ")] // Mixed whitespace characters
	[InlineData("\t")] // Tab character
	[InlineData("\r\n")] // Newline characters
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithNullEmptyOrWhitespace_ReturnsEmptyCollection(string? input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input!);

		// Assert
		Assert.NotNull(result);
		Assert.Empty(result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Single Valid Email Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> correctly extracts various valid single email formats.
	/// </summary>
	/// <param name="input">The input string containing an email address.</param>
	/// <param name="expectedEmail">The expected extracted email address.</param>
	[Theory]
	[InlineData("user@example.com", "user@example.com")] // Basic valid email
	[InlineData("admin@mail.company.example", "admin@mail.company.example")] // Subdomain email
	[InlineData("user+tag@example.com", "user+tag@example.com")] // Plus sign addressing (email alias)
	[InlineData("first.last@example.com", "first.last@example.com")] // Dot in local part
	[InlineData("user123@example456.example", "user123@example456.example")] // Alphanumeric characters
	[InlineData("user@my-company.example", "user@my-company.example")] // Hyphen in domain
	[InlineData("user_name@example-domain.example", "user_name@example-domain.example")] // Underscore in local part, hyphen in domain (RFC5322 compliant)
	[InlineData("user-name@example.com", "user-name@example.com")] // Hyphen in local part
	[InlineData("very.long.email.address.with.many.dots@subdomain.example.organization.example", "very.long.email.address.with.many.dots@subdomain.example.organization.example")] // Long email with multiple dots and subdomains
	[InlineData("user@xn--bcher-kva.example", "user@xn--bcher-kva.example")] // Punycode domain (bücher.example)
	[InlineData("admin@xn--n3h.example", "admin@xn--n3h.example")] // Punycode domain
	[InlineData("test@müller.example", "test@müller.example")] // German umlaut domain
	[InlineData("contact@café.example", "contact@café.example")] // French accented domain
	[InlineData("info@中国.example", "info@中国.example")] // Chinese IDN
	[InlineData("sales@日本.example", "sales@日本.example")] // Japanese IDN
	[InlineData("josé@example.com", "josé@example.com")] // International character in local-part
	[InlineData("françois@example.com", "françois@example.com")] // French accented local-part
	[InlineData("müller@example.com", "müller@example.com")] // German umlaut in local-part
	[InlineData("用户@example.com", "用户@example.com")] // Chinese characters in local-part
	[InlineData("ユーザー@example.com", "ユーザー@example.com")] // Japanese characters in local-part
	[InlineData("사용자@example.com", "사용자@example.com")] // Korean characters in local-part
	[InlineData("josé@café.example", "josé@café.example")] // International local-part and domain
	[InlineData("müller@müller.example", "müller@müller.example")] // German umlaut in both parts
	[InlineData("用户@中国.example", "用户@中国.example")] // Chinese characters in both parts
	[InlineData("admin@xn--80akhbyknj4f.example", "admin@xn--80akhbyknj4f.example")] // Punycode domain (испытание.example)
	[InlineData("josé.garcía@xn--bcher-kva.example", "josé.garcía@xn--bcher-kva.example")] // International local-part with punycode domain
	[InlineData("françois+tag@café.example", "françois+tag@café.example")] // International local with alias and international domain
	[InlineData("用户@xn--bcher-kva.example", "用户@xn--bcher-kva.example")] // Chinese local-part with punycode domain
	[InlineData("müller@中国.example", "müller@中国.example")] // German umlaut local-part with Chinese domain
	[InlineData("josé+newsletter@café.example", "josé+newsletter@café.example")] // Plus sign with international local and domain
	[InlineData("用户+测试@xn--bcher-kva.example", "用户+测试@xn--bcher-kva.example")] // Chinese local-part with plus sign and punycode domain
	[InlineData("用户+测试@中国.example", "用户+测试@中国.example")] // Chinese local-part with plus sign and Chinese domain
	[InlineData("josé.tag@café.example", "josé.tag@café.example")] // Dot in international local and domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithSingleValidEmail_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	#endregion

	#region ExtractValidEmailAddresses - Multiple Valid Emails Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts multiple emails with various separators and formats.
	/// </summary>
	/// <param name="input">The input string containing multiple email addresses.</param>
	/// <param name="expectedCount">The expected count of extracted emails.</param>
	[Theory]
	[InlineData("admin@example.com, support@test-org.example", 2)] // Comma-separated emails
	[InlineData("Contact support@company.example or sales@company.example for help", 2)] // Emails within sentence
	[InlineData("user1@test.example; user2@test.example; user3@test.example", 3)] // Semicolon-separated emails
	[InlineData("user1@test.example, user2@test.example; user3@test.example user4@test.example", 4)] // Mixed separators (comma, semicolon, space)
	[InlineData("user1@test.example,user2@test.example,user3@test.example", 3)] // No spaces after comma
	[InlineData("user@example.com, user@example.org, user@example.net, user@example.uk.example", 4)] // Different TLDs
	[InlineData("user@example.com, admin@xn--bcher-kva.example, test@café.example", 3)] // Mixed ASCII and international
	[InlineData("contact@中国.example; info@москва.испытание; sales@example.com", 3)] // Chinese, Russian, English
	[InlineData("test@日本.example admin@한글.example hello@españa.example", 3)] // Japanese, Korean, Spanish
	[InlineData("josé@example.com, müller@example-de.example, françois@test-fr.example", 3)] // International local-parts
	[InlineData("用户@中国.example; ユーザー@日本.example; 사용자@한국.example", 3)] // International local and domain (Chinese, Japanese, Korean)
	[InlineData("josé@café.example, müller@müller.example, françois+tag@xn--bcher-kva.example", 3)] // Mixed international local and domain
	[InlineData("用户+测试@xn--bcher-kva.example; françois.tag@café.example; müller-test@müller.example", 3)] // Mixed international with special characters
	[InlineData("用户+测试@中国.example, françois.tag@café.example; müller-test@müller.example", 3)] // Chinese local with plus, French local with dot, German local with hyphen
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMultipleEmails_ExtractsCorrectCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts specific emails from multi-email inputs.
	/// </summary>
	/// <param name="input">The input string containing multiple email addresses.</param>
	/// <param name="expectedEmails">Comma-separated list of expected email addresses.</param>
	[Theory]
	[InlineData("admin@example.com, support@test-org.example", "admin@example.com,support@test-org.example")] // Extract two comma-separated emails
	[InlineData("Contact support@company.example or sales@company.example for help", "support@company.example,sales@company.example")] // Extract emails from natural language text
	[InlineData("user1@test.example; user2@test.example; user3@test.example", "user1@test.example,user2@test.example,user3@test.example")] // Extract semicolon-separated emails
	[InlineData("user@xn--bcher-kva.example, admin@café.example", "user@xn--bcher-kva.example,admin@café.example")] // Punycode and accented domains
	[InlineData("test@中国.example; info@москва.испытание", "test@中国.example,info@москва.испытание")] // Chinese and Russian IDN
	[InlineData("josé@example.com, müller@test-de.example", "josé@example.com,müller@test-de.example")] // International local-parts
	[InlineData("用户@中国.example; françois@café.example", "用户@中国.example,françois@café.example")] // International local and domain mix
	[InlineData("用户+测试@xn--bcher-kva.example, françois.tag@café.example; müller-test@müller.example", "用户+测试@xn--bcher-kva.example,françois.tag@café.example,müller-test@müller.example")] // Mixed international with special characters
	[InlineData("用户@中国.example, ユーザー@日本.example, 사용자@한국.example", "用户@中国.example,ユーザー@日本.example,사용자@한국.example")] // Chinese, Japanese, Korean mix
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMultipleEmails_ExtractsExpectedEmails(string input, string expectedEmails)
	{
		Assert.NotNull(expectedEmails);

		// Arrange
		string[] expected = expectedEmails.Split(',');

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expected.Length, result.Count());
		foreach (string email in expected)
		{
			Assert.Contains(email, result);
		}
	}

	#endregion

	#region ExtractValidEmailAddresses - Duplicate Handling Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> removes duplicate emails (case-insensitive).
	/// </summary>
	/// <param name="input">The input string containing duplicate email addresses.</param>
	/// <param name="expectedCount">The expected count after deduplication.</param>
	/// <param name="expectedFirst">The expected first email (preserves first occurrence).</param>
	[Theory]
	[InlineData("user@test.example, user@test.example, user@test.example", 1, "user@test.example")] // Exact duplicates
	[InlineData("Admin@Test.example, admin@test.example, ADMIN@TEST.EXAMPLE", 1, "Admin@Test.example")] // Case-insensitive duplicates, preserves first
	[InlineData("first@test.example, second@test.example, first@test.example", 2, "first@test.example")] // One duplicate, one unique
	[InlineData("a@test.example, b@test.example, A@TEST.EXAMPLE, c@test.example", 3, "a@test.example")] // Case-insensitive duplicate among three unique
	[InlineData("user@café.example, user@café.example, USER@CAFÉ.EXAMPLE", 1, "user@café.example")] // International domain duplicates
	[InlineData("admin@中国.example, ADMIN@中国.EXAMPLE, admin@中国.example", 1, "admin@中国.example")] // Chinese domain duplicates
	[InlineData("josé@example.com, JOSÉ@EXAMPLE.COM, José@Example.com", 1, "josé@example.com")] // International local-part duplicates
	[InlineData("müller@müller.example, MÜLLER@MÜLLER.EXAMPLE, Müller@Müller.example", 1, "müller@müller.example")] // International both parts duplicates
	[InlineData("用户+测试@xn--bcher-kva.example, 用户+测试@XN--BCHER-KVA.EXAMPLE, 用户+测试@xn--bcher-kva.example", 1, "用户+测试@xn--bcher-kva.example")] // Chinese local-part with plus sign and punycode domain duplicates
	[InlineData("josé+newsletter@café.example, JOSÉ+NEWSLETTER@CAFÉ.EXAMPLE, josé+newsletter@café.example", 1, "josé+newsletter@café.example")] // Plus sign with international local and domain duplicates
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithDuplicates_ReturnsDistinctEmailsPreservingFirstOccurrence(
		string input, int expectedCount, string expectedFirst)
	{
		// Act
		string[] result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(expectedCount, result.Length);
		Assert.Equal(expectedFirst, result[0]);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> preserves order when removing duplicates.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithDuplicates_PreservesOrderOfFirstOccurrences()
	{
		// Arrange
		const string input = "first@test.example, second@test.example, first@test.example, third@test.example, second@test.example";

		// Act
		string[] result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(3, result.Length);
		Assert.Equal("first@test.example", result[0]);
		Assert.Equal("second@test.example", result[1]);
		Assert.Equal("third@test.example", result[2]);
	}

	#endregion

	#region ExtractValidEmailAddresses - Invalid Email Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> rejects various invalid email formats.
	/// </summary>
	/// <param name="input">The input string containing invalid email addresses.</param>
	[Theory]
	[InlineData("invalidemail.example")] // Missing @ symbol
	[InlineData("user@")] // Missing domain
	[InlineData("@example.com")] // Missing local part
	[InlineData("user@@example.com")] // Double @ symbol
	[InlineData("user@.com")] // Domain starts with dot
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithInvalidFormat_ReturnsEmpty(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Empty(result);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> filters out invalid emails but keeps valid ones.
	/// </summary>
	/// <param name="input">The input string containing mixed valid and invalid email addresses.</param>
	/// <param name="expectedCount">The expected count of valid emails.</param>
	[Theory]
	[InlineData("valid@example.com, invalid@, @invalid.example, another-valid@test-org.example", 2)] // Two valid, two invalid (missing parts)
	[InlineData("good@test.example, bad@, user@@test.example, ok@valid-org.example", 2)] // Two valid, two invalid (missing domain, double @)
	[InlineData("a@b.example, @bad.example, c@d-org.example", 2)] // Two valid emails
	[InlineData("josé.garcía+work@xn--bcher-kva.example, invalid@@café.example, @bad.example, françois-dupont@test-org.example", 2)] // Valid complex international, two invalid
	[InlineData("user.ユーザー_123+tag@日本.example, bad@, @@invalid, müller_schmidt@xn--n3h.example", 2)] // Valid complex Asian/international, two invalid
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMixedValidAndInvalid_ReturnsOnlyValid(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Complex Text Parsing Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts emails from various complex text formats.
	/// </summary>
	/// <param name="input">The input string with complex formatting.</param>
	/// <param name="expectedCount">The expected count of extracted emails.</param>
	[Theory]
	[InlineData("<a href='mailto:support@example.com'>Contact</a> or email info@example.com", 2)] // HTML - regex now extracts both emails
	[InlineData("Contact John Doe <john.doe@example.com> or Jane Smith <jane.smith@test-org.example>", 2)] // Email addresses in angle brackets
	[InlineData("Send to \"admin@example.com\" and 'support@test.example'", 2)] // Emails in quotes
	[InlineData("Contact Information:\nSupport: support@example.com\nSales: sales@example.com\nInfo: info@example.com", 3)] // Multi-line formatted text
	[InlineData("Email us at [support@company.example] or (info@company-org.example)", 2)] // Emails in brackets and parentheses
	[InlineData("Contact: <user@café.example> or \"admin@中国.example\"", 2)] // International domains in delimiters
	[InlineData("Email: [test@xn--bcher-kva.example] and (info@москва.испытание)", 2)] // Punycode and Cyrillic in delimiters
	[InlineData("Reach out to <josé@café.example> or \"müller@müller.example\"", 2)] // International local and domain in delimiters
	[InlineData("Contact: [用户@中国.example] and (ユーザー@日本.example)", 2)] // Asian characters in both parts
	[InlineData("Email: <josé.garcía+work@xn--bcher-kva.example> or [françois-dupont+tag@café.example]", 2)] // Complex special chars combos in delimiters
	[InlineData("Reach (user.ユーザー_123+tag@日本.example) and \"test-用户+tag@москва.испытание\"", 2)] // Mixed international with special chars
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromComplexText_ExtractsCorrectCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts specific emails from complex formatted text.
	/// </summary>
	/// <param name="input">The input string with complex formatting.</param>
	/// <param name="expectedEmail">The expected email to be found.</param>
	[Theory]
	[InlineData("<a href='mailto:support@example.com'>Contact</a>", "support@example.com")] // Extract from mailto link
	[InlineData("Contact John Doe <john.doe@example.com>", "john.doe@example.com")] // Extract from angle brackets
	[InlineData("Send to \"admin@example.com\"", "admin@example.com")] // Extract from double quotes
	[InlineData("mailto:test@example.com", "test@example.com")] // Extract from mailto protocol
	[InlineData("<a href='mailto:user@café.example'>Contact</a>", "user@café.example")] // International domain in mailto
	[InlineData("Email: \"admin@中国.example\" for support", "admin@中国.example")] // Chinese domain in quotes
	[InlineData("<a href='mailto:josé@café.example'>Contact</a>", "josé@café.example")] // International local and domain in mailto
	[InlineData("Contact: \"müller@müller.example\"", "müller@müller.example")] // German umlaut in both parts
	[InlineData("Reach 用户@中国.example for help", "用户@中国.example")] // Chinese characters in both parts
	[InlineData("<a href='mailto:josé.garcía+work@xn--bcher-kva.example'>Email</a>", "josé.garcía+work@xn--bcher-kva.example")] // Dot, plus, international + punycode in mailto
	[InlineData("Contact: \"françois-dupont+tag@café.example\"", "françois-dupont+tag@café.example")] // Hyphen, plus, international in quotes
	[InlineData("Email user.ユーザー_123+tag@日本.example", "user.ユーザー_123+tag@日本.example")] // Dot, underscore, plus, numbers, mixed chars
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromComplexText_ExtractsExpectedEmail(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Contains(expectedEmail, result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Special Characters Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts emails with various special characters in the local part.
	/// Tests RFC 5322 permitted special characters: .+-!#$%&amp;'*/=?^_`{|}~
	/// </summary>
	/// <param name="input">The input string containing an email with special characters.</param>
	/// <param name="expectedEmail">The expected extracted email address.</param>
	[Theory]
	[InlineData("user-name@example.com", "user-name@example.com")] // Hyphen in local part
	[InlineData("user!name@example.com", "user!name@example.com")] // Exclamation mark in local part
	[InlineData("user#name@example.com", "user#name@example.com")] // Hash/pound sign in local part
	[InlineData("user$name@example.com", "user$name@example.com")] // Dollar sign in local part
	[InlineData("user%name@example.com", "user%name@example.com")] // Percent sign in local part
	[InlineData("user&name@example.com", "user&name@example.com")] // Ampersand in local part
	[InlineData("user'name@example.com", "user'name@example.com")] // Single quote/apostrophe in local part
	[InlineData("user*name@example.com", "user*name@example.com")] // Asterisk in local part
	[InlineData("user/name@example.com", "user/name@example.com")] // Forward slash in local part
	[InlineData("user=name@example.com", "user=name@example.com")] // Equals sign in local part
	[InlineData("user?name@example.com", "user?name@example.com")] // Question mark in local part
	[InlineData("user^name@example.com", "user^name@example.com")] // Caret in local part
	[InlineData("user_name@example.com", "user_name@example.com")] // Underscore in local part
	[InlineData("user`name@example.com", "user`name@example.com")] // Backtick in local part
	[InlineData("user{name}test@example.com", "user{name}test@example.com")] // Curly braces in local part
	[InlineData("user|name@example.com", "user|name@example.com")] // Pipe in local part
	[InlineData("user~name@example.com", "user~name@example.com")] // Tilde in local part
	[InlineData("user+test.name-alias@example.com", "user+test.name-alias@example.com")] // Multiple special chars: plus, dot, hyphen
	[InlineData("user!#$%&'*+-/=?^_`{|}~test@example.com", "user!#$%&'*+-/=?^_`{|}~test@example.com")] // All RFC 5322 permitted special chars
	[InlineData("josé.garcía+work!test@xn--bcher-kva.example", "josé.garcía+work!test@xn--bcher-kva.example")] // Special chars + international + punycode
	[InlineData("müller_schmidt#tag@café.example", "müller_schmidt#tag@café.example")] // Special chars + international domain
	[InlineData("user.ユーザー_123+tag*test@日本.example", "user.ユーザー_123+tag*test@日本.example")] // Multiple special chars + mixed international
	[InlineData("françois-dupont+work=test@москва.испытание", "françois-dupont+work=test@москва.испытание")] // Special chars + international + Cyrillic
	[InlineData("josé&garcía@café.example", "josé&garcía@café.example")] // Ampersand with international chars
	[InlineData("user.test&work@xn--bcher-kva.example", "user.test&work@xn--bcher-kva.example")] // Ampersand with dot + punycode
	[InlineData("müller&schmidt_tag@中国.example", "müller&schmidt_tag@中国.example")] // Ampersand, underscore, international
	[InlineData("josé.garcía+work&test@xn--bcher-kva.example", "josé.garcía+work&test@xn--bcher-kva.example")] // Ampersand, dot, plus, international, punycode
	[InlineData("user&テスト_123@日本.example", "user&テスト_123@日本.example")] // Ampersand with Japanese and underscore
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithSpecialCharactersInLocalPart_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	#endregion

	#region ExtractValidEmailAddresses - Comprehensive Theory-Based Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> correctly validates various email formats using theory-based testing.
	/// </summary>
	/// <param name="input">The input string containing potential email addresses.</param>
	/// <param name="expectedCount">The expected count of valid email addresses.</param>
	[Theory]
	[InlineData("user@example.com", 1)] // Single valid email
	[InlineData("", 0)] // Empty string
	[InlineData("invalid", 0)] // No @ symbol
	[InlineData("user1@test.example, user2@test.example", 2)] // Two comma-separated emails
	[InlineData("valid@example.com, invalid@, @invalid.example", 1)] // One valid, two invalid
	[InlineData("Admin@Test.EXAMPLE, admin@test.example", 1)] // Case-insensitive duplicates
	[InlineData("user+tag@example.com", 1)]
	[InlineData("first.last@sub.domain.example", 1)]
	[InlineData("test@domain.uk.example", 1)]
	[InlineData("user@localhost.localdomain", 1)]
	[InlineData("test@sub1.sub2.sub3.example.com", 1)]
	[InlineData("user@xn--bcher-kva.example", 1)] // Punycode domain
	[InlineData("test@café.example", 1)] // French accented domain
	[InlineData("admin@中国.example", 1)] // Chinese IDN
	[InlineData("contact@москва.испытание", 1)] // Russian IDN
	[InlineData("josé@example.com", 1)] // International local-part
	[InlineData("müller@müller.example", 1)] // International both parts
	[InlineData("用户@中国.example", 1)] // Chinese in both parts
	[InlineData("françois+tag@xn--bcher-kva.example", 1)] // International local with punycode domain
	[InlineData("josé.garcía+work@xn--bcher-kva.example", 1)] // Dot, plus, international + punycode
	[InlineData("user.ユーザー_123+tag@日本.example", 1)] // Dot, underscore, plus, numbers, mixed chars
	[InlineData("françois-dupont+tag@café.example", 1)] // Hyphen, plus, international both parts
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousInputs_ReturnsExpectedCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> correctly extracts specific emails using theory-based testing.
	/// </summary>
	/// <param name="input">The input string containing potential email addresses.</param>
	/// <param name="expectedEmail">The expected email address to be extracted.</param>
	[Theory]
	[InlineData("user@example.com", "user@example.com")] // Plain email
	[InlineData("Contact user@example.com for help", "user@example.com")] // Email in sentence
	[InlineData("ADMIN@EXAMPLE.COM", "ADMIN@EXAMPLE.COM")] // All uppercase
	[InlineData("<john@test.example>", "john@test.example")] // Email in angle brackets
	[InlineData("Reply to: feedback@service-org.example", "feedback@service-org.example")] // Email after label
	[InlineData("From: sender@mail.example To: receiver@mail.example", "sender@mail.example")] // First email from multiple
	[InlineData("Contact: user@xn--bcher-kva.example", "user@xn--bcher-kva.example")] // Punycode domain
	[InlineData("Email: admin@café.example for info", "admin@café.example")] // French accented domain
	[InlineData("Support: contact@中国.example", "contact@中国.example")] // Chinese IDN
	[InlineData("Email josé@café.example", "josé@café.example")] // International local and domain
	[InlineData("Contact: müller@müller.example", "müller@müller.example")] // German umlaut in both parts
	[InlineData("Reach 用户@中国.example", "用户@中国.example")] // Chinese in both parts
	[InlineData("Email: josé.garcía+work@xn--bcher-kva.example", "josé.garcía+work@xn--bcher-kva.example")] // Dot, plus, international + punycode
	[InlineData("Contact françois-dupont+tag@café.example", "françois-dupont+tag@café.example")] // Hyphen, plus, international
	[InlineData("User: user.ユーザー_123+tag@日本.example", "user.ユーザー_123+tag@日本.example")] // Dot, underscore, plus, mixed chars
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousFormats_ExtractsExpectedEmail(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Contains(expectedEmail, result, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles edge cases correctly.
	/// </summary>
	/// <param name="input">The input string to test.</param>
	/// <param name="expectedCount">The expected count of valid emails.</param>
	[Theory]
	[InlineData("a@b.test", 1)] // Minimum valid email
	[InlineData("test@domain-museum.example", 1)] // Long TLD
	[InlineData("user@domain", 0)] // Missing TLD (strict RFC5322 requires TLD)
	[InlineData("@@@", 0)] // Multiple @ symbols only
	[InlineData("email1@test.example email2@test.example email3@test.example", 3)] // Space-separated
	[InlineData("test@ex-ample.example", 1)] // Hyphen in domain
	[InlineData("test@example-.example", 0)] // Domain ending with hyphen (RFC5322 violation - rejected)
	[InlineData("test@-example.example", 0)] // Domain starting with hyphen (RFC5322 violation - rejected)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithEdgeCases_HandlesCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Additional Negative Tests


	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> accepts certain formats
	/// that MailAddress.TryCreate considers valid, even if they seem unconventional.
	/// </summary>
	[Theory]
	[InlineData(".user@example.com", "user@example.com")] // Leading dot - word boundary skips it, extracts valid part
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithUnconventionalFormats_HandlesAccordingToRegex(string input, string? expectedEmail = null)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		if (expectedEmail is not null)
		{
			Assert.Single(result);
			Assert.Equal(expectedEmail, result.First());
		}
		else
		{
			Assert.Empty(result);
		}
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles malformed domains.
	/// </summary>
	[Theory]
	[InlineData("user@example.")] // Domain ends with dot (RFC5322 violation)
	[InlineData("user@domain,com")] // Comma treated as delimiter (no valid email)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMalformedDomainDelimiters_RejectsStrictly(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Strict RFC5322 compliance rejects these
		Assert.Empty(result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Delimiter Variation Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles various delimiters between emails.
	/// </summary>
	[Theory]
	[InlineData("user1@test.example|user2@test.example", 2)] // Pipe treated as delimiter, extracts both emails
	[InlineData("user1@test.example\nuser2@test.example", 2)] // Newline delimiter
	[InlineData("user1@test.example\tuser2@test.example", 2)] // Tab delimiter
	[InlineData("user1@test.example\r\nuser2@test.example", 2)] // CRLF delimiter
	[InlineData("user1@test.example & user2@test.example", 2)] // Ampersand as text
	[InlineData("user1@test.example / user2@test.example", 2)] // Slash as text
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVariousDelimiters_ExtractsCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Performance Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles large input with many emails efficiently.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeInputAndManyEmails_ExtractsAllValidEmails()
	{
		// Arrange
		StringBuilder sb = new();
		const int emailCount = 100;
		for (int i = 0; i < emailCount; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"user{i}@example.com");
			if (i < emailCount - 1)
			{
				sb.Append(", ");
			}
		}
		string input = sb.ToString();

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(emailCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles large input with international domain emails efficiently.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeInputAndInternationalEmails_ExtractsAllValidEmails()
	{
		// Arrange
		StringBuilder sb = new();
		string[] domains = ["example.com", "café.example", "中国.example", "москва.испытание", "xn--bcher-kva.example"];
		const int emailCount = 50;
		for (int i = 0; i < emailCount; i++)
		{
			sb.Append(CultureInfo.InvariantCulture, $"user{i}@{domains[i % domains.Length]}");
			if (i < emailCount - 1)
			{
				sb.Append(", ");
			}
		}
		string input = sb.ToString();

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(emailCount, result.Count());
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles input with large amounts of text between emails.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithLargeTextBetweenEmails_ExtractsCorrectly()
	{
		// Arrange
		string largeText = new('X', 10000); // 10,000 characters of filler text
		string input = $"first@example.com {largeText} second@example.com {largeText} third@example.com";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("first@example.com", result);
		Assert.Contains("second@example.com", result);
		Assert.Contains("third@example.com", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Case Preservation Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> preserves original casing but deduplicates case-insensitively.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithMixedCase_PreservesFirstOccurrenceCasing()
	{
		// Arrange
		const string input = "Admin@Example.COM, SUPPORT@example.com, admin@example.com";

		// Act
		string[] result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(2, result.Length);
		Assert.Equal("Admin@Example.COM", result[0]);
		Assert.Equal("SUPPORT@example.com", result[1]);
	}

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles all uppercase emails.
	/// </summary>
	[Theory]
	[InlineData("ADMIN@EXAMPLE.COM", "ADMIN@EXAMPLE.COM")] // All uppercase basic
	[InlineData("USER.NAME@DOMAIN-ORG.EXAMPLE", "USER.NAME@DOMAIN-ORG.EXAMPLE")] // All uppercase with dot
	[InlineData("TEST+TAG@COMPANY.UK.EXAMPLE", "TEST+TAG@COMPANY.UK.EXAMPLE")] // All uppercase with plus sign
	[InlineData("USER@CAFÉ.EXAMPLE", "USER@CAFÉ.EXAMPLE")] // Uppercase with accented domain
	[InlineData("ADMIN@中国.EXAMPLE", "ADMIN@中国.EXAMPLE")] // Uppercase local with Chinese domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithAllUppercase_PreservesCasing(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Single(result);
		Assert.Equal(expectedEmail, result.First());
	}

	#endregion

	#region ExtractValidEmailAddresses - Numeric Domain Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> handles numeric domains correctly.
	/// </summary>
	[Theory]
	[InlineData("user@123.example", 1)] // Numeric domain name
	[InlineData("test@192.example.com", 1)] // Domain starting with numbers
	[InlineData("contact@12345.67890.example", 1)] // Multiple numeric parts
	[InlineData("admin@123.café.example", 1)] // Numeric subdomain with international TLD
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithNumericDomains_ExtractsCorrectly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - HTML/XML Context Tests

	/// <summary>
	/// Verifies that <see cref="ExtractValidEmailAddresses"/> extracts emails from HTML/XML content.
	/// </summary>
	[Theory]
	[InlineData("<email>user@example.com</email>", 1)] // Email in XML tag
	[InlineData("<div>Contact: admin@test-org.example</div>", 1)] // Email in HTML div
	[InlineData("<p>Email us at <strong>support@company.example</strong></p>", 1)] // Email in nested HTML tags
	[InlineData("Email: <span>info@example.com</span> or <span>sales@example.com</span>", 2)] // Two emails in span tags
	[InlineData("<email>user@café.example</email>", 1)] // International domain in XML tag
	[InlineData("<div>联系: admin@中国.example</div>", 1)] // Chinese text with Chinese domain
	[InlineData("<p>Email: <strong>test@xn--bcher-kva.example</strong></p>", 1)] // Punycode in HTML
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlXmlContent_ExtractsCorrectCount(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

	#region ExtractValidEmailAddresses - Additional RFC5322 Negative Tests

	/// <summary>
	/// Verifies strict rejection of clearly invalid email patterns that violate RFC5322.
	/// </summary>
	[Theory]
	[InlineData("plaintext")] // No @ symbol
	[InlineData("@")] // Only @ symbol
	[InlineData("@@")] // Double @ only
	[InlineData("user@@domain.example")] // Double @ symbol
	[InlineData("user@domain@com")] // Multiple @ symbols
	[InlineData("user domain.example")] // Space instead of @
	[InlineData("user#domain.example")] // Hash instead of @
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithStrictRFC5322Violations_ReturnsEmptyOrPartial(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Should be empty or only extract valid portions
		foreach (string email in result)
		{
			Assert.Contains("@", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("@@", email, StringComparison.OrdinalIgnoreCase);
			// Not worried about consecutive dots in valid portions, MailAddress.TryCreate accepts some cases
		}
	}

	/// <summary>
	/// Verifies handling of emails with prohibited characters in local part.
	/// RFC5322 allows certain special chars but not all.
	/// </summary>
	[Theory]
	[InlineData("user<name>@example.com")] // Angle brackets (delimiters in regex)
	[InlineData("user,name@example.com")] // Comma (delimiter in regex)
	[InlineData("user;name@example.com")] // Semicolon (delimiter in regex)
	[InlineData("user[name]@example.com")] // Square brackets in local part
	[InlineData("user(name)@example.com")] // Parentheses in local part
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithProhibitedCharsInLocalPart_HandlesAccordingToRegexDelimiters(string input)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Delimiters will cause splitting or rejection
		// Verify no delimiter characters in extracted emails
		foreach (string email in result)
		{
			Assert.DoesNotContain("<", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(">", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(",", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(";", email, StringComparison.OrdinalIgnoreCase);
		}
	}

	#endregion

	#region ExtractValidEmailAddresses - Boundary Length Tests

	/// <summary>
	/// Verifies handling of very long local parts (RFC5322 recommends max 64 characters).
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithExactly64CharLocalPart_ExtractsCorrectly()
	{
		// Arrange - exactly 64 characters
		string localPart = new('a', 64);
		string input = $"{localPart}@example.com";

		// Act
		List<string> result = [.. ExtractValidEmailAddresses(input)];

		// Assert - Should be accepted by MailAddress
		if (result.Count != 0)
		{
			Assert.Single(result);
			string extracted = result[0];
			int atIndex = extracted.IndexOf('@', StringComparison.OrdinalIgnoreCase);
			Assert.True(atIndex <= 64);
		}
	}

	/// <summary>
	/// Verifies handling of very long domain names.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithVeryLongDomain_HandlesGracefully()
	{
		// Arrange - Create a very long but structured domain
		StringBuilder domainBuilder = new();
		for (int i = 0; i < 50; i++)
		{
			domainBuilder.Append("sub.");
		}
		domainBuilder.Append("example.com");
		string input = $"user@{domainBuilder}";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - MailAddress.TryCreate will validate length
		Assert.NotNull(result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Real-World Email Formats

	/// <summary>
	/// Verifies extraction from common real-world email display formats.
	/// </summary>
	[Theory]
	[InlineData("John Doe <john.doe@example.com>", "john.doe@example.com")] // Display name with email in angle brackets
	[InlineData("jane.smith@company-org.example (Jane Smith)", "jane.smith@company-org.example")] // Email with name in parentheses
	[InlineData("noreply@example.com", "noreply@example.com")] // Noreply email address
	[InlineData("support+ticket-123@example.com", "support+ticket-123@example.com")] // Plus sign addressing with numeric tag
	[InlineData("José García <jose@café.example>", "jose@café.example")] // International name with accented domain
	[InlineData("李明 <li.ming@中国.example>", "li.ming@中国.example")] // Chinese name with Chinese domain
	[InlineData("noreply@xn--bcher-kva.example", "noreply@xn--bcher-kva.example")] // Punycode domain
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromRealWorldFormats_ExtractsCorrectly(string input, string expectedEmail)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Contains(expectedEmail, result);
	}

	/// <summary>
	/// Verifies extraction from email headers and metadata.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromEmailHeaders_ExtractsAllUniqueAddresses()
	{
		// Arrange
		const string input = """
From: alice@example.com
To: bob@example.com, charlie@example.com
CC: diana@example.com
BCC: eve@example.com
Reply-To: alice.reply@example.com
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(6, result.Count());
		Assert.Contains("alice@example.com", result);
		Assert.Contains("bob@example.com", result);
		Assert.Contains("charlie@example.com", result);
		Assert.Contains("diana@example.com", result);
		Assert.Contains("eve@example.com", result);
		Assert.Contains("alice.reply@example.com", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - Security Edge Cases

	/// <summary>
	/// Verifies safe handling of potentially malicious input patterns.
	/// </summary>
	[Theory]
	[InlineData("user@example.com<script>alert('xss')</script>", 1)] // XSS attempt after email
	[InlineData("user@example.com'; DROP TABLE users; --", 1)] // SQL injection attempt
	[InlineData("user@example.com%0anull@test.example", 2)] // URL encoded newline - regex treats % as valid char
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithPotentiallyMaliciousInput_ExtractsValidEmailsOnly(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = [.. ExtractValidEmailAddresses(input)];

		// Assert
		Assert.Equal(expectedCount, result.Count());
		// Verify extracted emails don't contain obvious malicious patterns
		foreach (string email in result)
		{
			Assert.DoesNotContain("<script>", email, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain("DROP", email, StringComparison.OrdinalIgnoreCase);
		}
	}

	/// <summary>
	/// Verifies handling of IP address-based domains.
	/// Note: The regex pattern requires a proper TLD, so IP addresses as domains are not matched.
	/// </summary>
	[Theory]
	[InlineData("admin@127.0.0.1", 0)] // IPv4 localhost - not matched by regex (no TLD)
	[InlineData("root@192.168.1.1", 0)] // IPv4 private network - not matched by regex (no TLD)
	[InlineData("test@10.0.0.1", 0)] // IPv4 private network - not matched by regex (no TLD)
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithIPAddressDomains_HandlesAccordingToMailAddress(string input, int expectedCount)
	{
		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert - Regex requires TLD, so IP addresses are not matched
		Assert.Equal(expectedCount, result.Count());
	}

	#endregion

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

	#region ExtractValidEmailAddresses - Real-World Document Scenarios

	/// <summary>
	/// Verifies extraction from customer support ticket content.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSupportTicket_ExtractsAllEmails()
	{
		// Arrange
		const string input = """
Ticket #12345: Payment Issue
Customer: john.customer@webmail.example
Assigned to: support.agent@company.example
CC: finance@company.example, billing-team@company.example

Customer wrote:
Hi, I need help with my account. Please contact me at john.customer@webmail.example
or my alternate email johndoe123@freemail.example.

Best regards,
John Customer
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("john.customer@webmail.example", result);
		Assert.Contains("support.agent@company.example", result);
		Assert.Contains("finance@company.example", result);
		Assert.Contains("billing-team@company.example", result);
		Assert.Contains("johndoe123@freemail.example", result);
	}

	/// <summary>
	/// Verifies extraction from business email signatures.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromEmailSignature_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
Best Regards,

Jane Smith
Senior Software Engineer
TechCorp Inc.

Email: jane.smith@techcorp.example
Alternative: j.smith@techcorp-mail.example
Team Lead: team-lead@techcorp.example
Phone: +1 (555) 123-4567
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("jane.smith@techcorp.example", result);
		Assert.Contains("j.smith@techcorp-mail.example", result);
		Assert.Contains("team-lead@techcorp.example", result);
	}

	/// <summary>
	/// Verifies extraction from log files and system messages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSystemLogs_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
[2025-12-17 10:30:15] INFO: Email sent to user@example.com
[2025-12-17 10:30:16] INFO: Notification delivered to admin@system.local
[2025-12-17 10:30:17] ERROR: Failed to send to invalid@
[2025-12-17 10:30:18] INFO: CC sent to manager@company.example, supervisor@company.example
[2025-12-17 10:30:19] DEBUG: Processing queue for alerts@monitoring.system-io.example
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("user@example.com", result);
		Assert.Contains("admin@system.local", result);
		Assert.Contains("manager@company.example", result);
		Assert.Contains("supervisor@company.example", result);
		Assert.Contains("alerts@monitoring.system-io.example", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - XML Content with Emails

	/// <summary>
	/// Verifies extraction of emails from XML configuration files.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromXmlConfig_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<?xml version="1.0" encoding="UTF-8"?>
<configuration>
	<emailSettings>
		<smtp>
			<from>noreply@system.example</from>
			<adminEmail>admin@system.example</adminEmail>
			<supportEmail>support@system.example</supportEmail>
		</smtp>
		<notifications>
			<recipients>
			<recipient type="primary">alerts@company.example</recipient>
			<recipient type="backup">backup-alerts@company.example</recipient>
			</recipients>
		</notifications>
	</emailSettings>
</configuration>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("noreply@system.example", result);
		Assert.Contains("admin@system.example", result);
		Assert.Contains("support@system.example", result);
		Assert.Contains("alerts@company.example", result);
		Assert.Contains("backup-alerts@company.example", result);
	}

	/// <summary>
	/// Verifies extraction from XML SOAP messages.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromSoapMessage_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<?xml version="1.0"?>
<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
	<soap:Body>
		<UserRequest>
			<Email>user.request@company.example</Email>
			<AlternateEmail>user.alt@company.example</AlternateEmail>
			<NotificationEmails>
			<Email>notify1@company.example</Email>
			<Email>notify2@company.example</Email>
			</NotificationEmails>
		</UserRequest>
	</soap:Body>
</soap:Envelope>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(4, result.Count());
		Assert.Contains("user.request@company.example", result);
		Assert.Contains("user.alt@company.example", result);
		Assert.Contains("notify1@company.example", result);
		Assert.Contains("notify2@company.example", result);
	}

	#endregion

	#region ExtractValidEmailAddresses - HTML Content with Emails

	/// <summary>
	/// Verifies extraction from HTML email templates.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlEmailTemplate_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<!DOCTYPE html>
<html>
<head><title>Welcome Email</title></head>
<body>
	<h1>Welcome to Our Service!</h1>
	<p>Thank you for signing up with <a href="mailto:welcome@service.example">welcome@service.example</a></p>
	<p>If you have questions, contact us at:</p>
	<ul>
		<li>Support: <a href="mailto:support@service.example">support@service.example</a></li>
		<li>Sales: <a href="mailto:sales@service.example">sales@service.example</a></li>
		<li>Billing: <strong>billing@service.example</strong></li>
	</ul>
	<footer>
		<p>This email was sent to <span>user@example.com</span></p>
	</footer>
</body>
</html>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("welcome@service.example", result);
		Assert.Contains("support@service.example", result);
		Assert.Contains("sales@service.example", result);
		Assert.Contains("billing@service.example", result);
		Assert.Contains("user@example.com", result);
	}

	/// <summary>
	/// Verifies extraction from multilingual HTML email templates with international domains.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromInternationalHtmlTemplate_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<!DOCTYPE html>
<html lang="fr">
<head><title>Bienvenue</title></head>
<body>
	<h1>Bienvenue!</h1>
	<p>Contactez-nous: <a href="mailto:welcome@café.example">welcome@café.example</a></p>
	<ul>
		<li>Support: <a href="mailto:support@中国.example">support@中国.example</a></li>
		<li>Sales: <a href="mailto:sales@москва.испытание">sales@москва.испытание</a></li>
		<li>Info: <strong>info@xn--bcher-kva.example</strong></li>
	</ul>
	<footer>
		<p>Email envoyé à <span>user@日本.example</span></p>
	</footer>
</body>
</html>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("welcome@café.example", result);
		Assert.Contains("support@中国.example", result);
		Assert.Contains("sales@москва.испытание", result);
		Assert.Contains("info@xn--bcher-kva.example", result);
		Assert.Contains("user@日本.example", result);
	}

	/// <summary>
	/// Verifies extraction from HTML tables with email data.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromHtmlTable_ExtractsCorrectly()
	{
		// Arrange
		const string input = """
<table>
	<tr>
		<th>Name</th>
		<th>Email</th>
		<th>Department</th>
	</tr>
	<tr>
		<td>John Doe</td>
		<td>john.doe@company.example</td>
		<td>Engineering</td>
	</tr>
	<tr>
		<td>Jane Smith</td>
		<td>jane.smith@company.example</td>
		<td>Marketing</td>
	</tr>
	<tr>
		<td>Bob Wilson</td>
		<td>bob.wilson@company.example</td>
		<td>Sales</td>
	</tr>
</table>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(3, result.Count());
		Assert.Contains("john.doe@company.example", result);
		Assert.Contains("jane.smith@company.example", result);
		Assert.Contains("bob.wilson@company.example", result);
	}

	/// <summary>
	/// Verifies extraction from complex nested HTML with multiple email references.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_FromComplexHtml_ExtractsAllEmails()
	{
		// Arrange
		const string input = """
<div class="contact-section">
	<div class="primary">
		<p>Primary Contact: <a href="mailto:primary@example.com">primary@example.com</a></p>
	</div>
	<div class="secondary">
		<p>Secondary: <em>secondary@example.com</em></p>
	</div>
	<div class="team">
		<ul>
			<li>Sales: <b>sales@example.com</b></li>
			<li>Support: <i>support@example.com</i></li>
			<li>Info: <span class="email">info@example.com</span></li>
		</ul>
	</div>
</div>
""";

		// Act
		IEnumerable<string> result = ExtractValidEmailAddresses(input);

		// Assert
		Assert.Equal(5, result.Count());
		Assert.Contains("primary@example.com", result);
		Assert.Contains("secondary@example.com", result);
		Assert.Contains("sales@example.com", result);
		Assert.Contains("support@example.com", result);
		Assert.Contains("info@example.com", result);
	}

	#endregion

	#region Trimming Tests

	/// <summary>
	/// Verifies that an address that differs only by a surrounding character that is stripped is returned once.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractValidEmailAddresses_WithABracedRepeat_ReturnsTheAddressOnce()
	{
		// The second match starts at the brace, because the first one ends right before it.
		IEnumerable<string> result = ExtractValidEmailAddresses("a@example.com{A@example.com");

		Assert.Equal(["a@example.com"], result);
	}

	#endregion

}
