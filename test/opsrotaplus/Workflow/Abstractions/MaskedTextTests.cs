// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Pins what version 1 of <see cref="MaskedText"/> masks and what it leaves alone. The expected values come from the
/// documented rules: an e-mail address, a <c>+</c> number of 8 to 15 digits, or a separated 3-3-4 group.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MaskedTextTests
{
	[Theory]
	[InlineData("jane.doe@example.com", "[email]")]
	[InlineData("Mail jane+ops@mail.example.co.uk.", "Mail [email].")]
	[InlineData("<o'brien_1%x@sub-domain.example.org>", "<[email]>")]
	[InlineData("user 'jane@example.com' locked", "user '[email]' locked")]
	[InlineData("mailto:jane@example.com,john@example.com", "mailto:[email],[email]")]
	[InlineData("jürgen@münchen.de", "[email]")]
	[InlineData("a@b.xn--p1ai", "[email]")]
	[InlineData("+12025550143", "[phone]")]
	[InlineData("+12345678", "[phone]")]
	[InlineData("+123456789012345", "[phone]")]
	[InlineData("Call +1 202 555 0143 now", "Call [phone] now")]
	[InlineData("+44 (0)20 7946-0958", "[phone]")]
	[InlineData("+33.1.23.45.67.89", "[phone]")]
	[InlineData("(+1) 202-555-0143", "([phone]")]
	[InlineData("+49\u00a030\u00a012345678", "[phone]")]
	[InlineData("+1\u2011202\u2011555\u20110143", "[phone]")]
	[InlineData("202-555-0143", "[phone]")]
	[InlineData("(202) 555-0143", "[phone]")]
	[InlineData("(202)555.0143", "[phone]")]
	[InlineData("tel 202 555 0143.", "tel [phone].")]
	[InlineData("1-202-555-0143", "1-[phone]")]
	[InlineData("202-555-0143/202-555-0199", "[phone]/[phone]")]
	[InlineData("+12025550143+12025550199", "[phone][phone]")]
	[InlineData("+12025550143(202) 555-0199", "[phone]")]
	[InlineData("+44 20 7946 0958 202-555-0143", "[phone]")]
	[InlineData("+12025550143 2026-12-27", "[phone] 2026-12-27")]
	[InlineData("jane@example.com +1 202 555 0143", "[email] [phone]")]
	public void Constructor_MasksAddressesAndNumbers(string text, string expected)
		=> Assert.Equal(expected, new MaskedText(text).Value);

	[Theory]
	[InlineData("")]
	[InlineData("Disk full on db01")]
	[InlineData("ticket INC0012345, id 4111111111111111")]
	[InlineData("2025550143")]
	[InlineData("11111111-2222-3333-4444-555555555555")]
	[InlineData("3f2b9c1a-4d5e-4f60-8a7b-123456789012")]
	[InlineData("3f2b9c1a4d5e4f608a7b123456789012")]
	[InlineData("2026-12-27T10:15:30.1234567Z")]
	[InlineData("2026-12-27T10:15:30+05:30")]
	[InlineData("Sun Dec 27 10:15:30 +0000 2026")]
	[InlineData("27.12.2026 10:15:30")]
	[InlineData("192.168.100.200 and 10.0.0.1:8443")]
	[InlineData("fe80::1ff:fe23:4567:890a")]
	[InlineData("admin@10.1.2.3")]
	[InlineData("root@localhost")]
	[InlineData("@oncall please check @ 10:00")]
	[InlineData("USD 1,234,567.89 and 12500.00")]
	[InlineData("+5% and +1234567 bytes")]
	[InlineData("+123456789012345678")]
	[InlineData("build 123-45-6789, range 100-200")]
	[InlineData("[email] and [phone]")]
	public void Constructor_LeavesOtherTextAlone(string text)
		=> Assert.Equal(text, new MaskedText(text).Value);

	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seeded generator of test inputs.")]
	public void Masking_AMaskedText_ChangesNothing()
	{
		string[] parts = ["jane@example.com", "+1", "202", "555", "0143", "(202)", "+", "-", " ", ".", "@", "(", ")", "a", "9", "[", ":00", "a@b.co", "co1x@z.org"];
		Random random = new(20261227);

		for (int run = 0; run < 5_000; run++)
		{
			string text = string.Concat(Enumerable.Range(0, random.Next(1, 14)).Select(_ => parts[random.Next(parts.Length)]));
			string once = new MaskedText(text).Value;

			Assert.Equal(once, new MaskedText(once).Value);
		}
	}

	[Theory]
	[InlineData("a", "")]
	[InlineData("a.", "@")]
	[InlineData("a@", "")]
	[InlineData("1.", "")]
	[InlineData("+1 ", "x")]
	[InlineData("+", "")]
	[InlineData("(123)", "")]
	[InlineData("123-", "")]
	[InlineData("'", "")]
	public void Constructor_StaysBoundedOnAHostileLongText(string unit, string end)
	{
		ArgumentNullException.ThrowIfNull(unit);
		ArgumentNullException.ThrowIfNull(end);
		string text = string.Concat(Enumerable.Repeat(unit, (MaskedText.MaxLength - end.Length) / unit.Length)) + end;
		Stopwatch watch = Stopwatch.StartNew();

		_ = new MaskedText(text);
		_ = new MaskedText("x@" + text[..^2]);

		// Far above the expected time, so a slow build agent passes; quadratic matching would not.
		Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"Masking took {watch.Elapsed}.");
	}

	[Fact]
	public void Constructor_RefusesATextThatIsTooLong_WithoutQuotingIt()
	{
		ArgumentException error = Assert.Throws<ArgumentException>(
			() => new MaskedText("jane@example.com " + new string('a', MaskedText.MaxLength)));

		Assert.DoesNotContain("jane", error.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void Constructor_RefusesATextThatMaskingMakesTooLong()
	{
		string text = string.Concat(Enumerable.Repeat("a@b.co ", MaskedText.MaxLength / 7));

		Assert.Throws<ArgumentException>(() => new MaskedText(text));
	}

	[Fact]
	public void Conversion_FromString_Masks_AndKeepsNull()
	{
		MaskedText? masked = "jane@example.com";
		MaskedText? none = (string?)null;

		Assert.Equal("[email]", masked?.ToString());
		Assert.Null(none);
		Assert.Equal(new MaskedText("john@example.com"), masked);
	}
}
