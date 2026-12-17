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
public sealed partial class MailUtilsTests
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

}
