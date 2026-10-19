// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow;

/// <summary>
/// Proves the one rule for instance ids, entity names and entity keys: which characters they may hold, their length,
/// and that a reason never repeats the value it refuses.
/// </summary>
/// <remarks>
/// The cases that hold control characters or an unpaired surrogate are looped inside one test each rather than passed
/// as theory data, because such strings do not survive a test runner's serialization of its data.
/// </remarks>
public sealed class InstanceIdRuleTests
{
	private const string FIELD = "InstanceId";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidate_AValidId_IsAccepted()
	{
		(string Label, string Value)[] valid =
		[
			("a 32-character GUID", Guid.NewGuid().ToString("N")),
			("separators", "a:b_c-d@e"),
			("a Latin letter with an accent", "é"),
			("a Japanese word", "日本語"),
			("a Cyrillic word", "Заказ"),
			("a letter and a combining mark", "é"),
			("an Arabic-Indic digit", "٣"),
			("a Devanagari digit", "३"),
			("255 ASCII characters", new string('a', 255)),
			("255 accented letters", new string('é', 255)),
			("an entity id", "@counter@tenant@42"),
		];

		foreach ((string label, string value) in valid)
		{
			Assert.True(InstanceIdRule.TryValidate(value, FIELD, out string? reason), $"{label} was refused: {reason}");
			Assert.Null(reason);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidate_AnInvalidId_IsRefusedWithAReason()
	{
		(string Label, string? Value)[] invalid =
		[
			("null", null),
			("empty", string.Empty),
			("256 characters", new string('a', 256)),
			("128 characters of two UTF-16 units each", string.Concat(Enumerable.Repeat(char.ConvertFromUtf32(0x1D49C), 128))),
			("a dot", "."),
			("two dots", ".."),
			("a dot inside", "a.b"),
			("a slash", "a/b"),
			("a backslash", "a\\b"),
			("a percent escape", "a%2Fb"),
			("a space", "a b"),
			("a tab", "a\tb"),
			("a line feed", "a\nb"),
			("U+0085", "a\u0085b"),
			("DEL", "a\u007fb"),
			("NUL", "a\0b"),
			("an unpaired high surrogate", "a\ud800b"),
			("an unpaired low surrogate", "a\udc00b"),
			("an emoji", "a\U0001F600"),
			("an empty entity name", "@@k"),
			("an empty entity key", "@a@"),
		];

		foreach ((string label, string? value) in invalid)
		{
			Assert.False(InstanceIdRule.TryValidate(value, FIELD, out string? reason), $"{label} was accepted");
			Assert.False(string.IsNullOrWhiteSpace(reason), $"{label} was refused without a reason");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidate_AnEntityIdOfMoreThan255Characters_IsRefusedThoughItsPartsAreEachValid()
	{
		string name = new('n', 128);
		string key = new('k', 126);

		Assert.True(InstanceIdRule.TryValidateEntityName(name, "entityName", out _));
		Assert.True(InstanceIdRule.TryValidateEntityKey(key, "entityKey", out _));
		Assert.False(InstanceIdRule.TryValidate($"@{name}@{key}", FIELD, out _));
		Assert.True(InstanceIdRule.TryValidate($"@{name}@{key[..^1]}", FIELD, out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidateEntityName_AnyAtSign_IsRefused()
	{
		Assert.False(InstanceIdRule.TryValidateEntityName("a@b", "entityName", out string? reason));
		Assert.Contains("entityName", reason, StringComparison.Ordinal);
		Assert.True(InstanceIdRule.TryValidateEntityName("a:b_c-d", "entityName", out _));
		Assert.False(InstanceIdRule.TryValidateEntityName(string.Empty, "entityName", out _));
		Assert.False(InstanceIdRule.TryValidateEntityName(null, "entityName", out _));
		Assert.False(InstanceIdRule.TryValidateEntityName("a.b", "entityName", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidateEntityName_TheLongestNameLeavesRoomForAKey()
	{
		string longest = new('n', 252);

		Assert.True(InstanceIdRule.TryValidateEntityName(longest, "entityName", out _));
		Assert.True(InstanceIdRule.TryValidate($"@{longest}@k", FIELD, out _));
		Assert.False(InstanceIdRule.TryValidateEntityName(longest + "n", "entityName", out string? reason));
		Assert.Contains("entityName", reason, StringComparison.Ordinal);
		Assert.Contains("252", reason, StringComparison.Ordinal);
		Assert.DoesNotContain(longest, reason, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryValidateEntityKey_AnAtSignIsAccepted_ButAnEmptyKeyIsNot()
	{
		Assert.True(InstanceIdRule.TryValidateEntityKey("a@b", "entityKey", out string? reason));
		Assert.Null(reason);
		Assert.True(InstanceIdRule.TryValidateEntityKey("@", "entityKey", out _));
		Assert.False(InstanceIdRule.TryValidateEntityKey(string.Empty, "entityKey", out string? emptyReason));
		Assert.Contains("entityKey", emptyReason, StringComparison.Ordinal);
		Assert.False(InstanceIdRule.TryValidateEntityKey(null, "entityKey", out _));
		Assert.False(InstanceIdRule.TryValidateEntityKey(new string('k', 256), "entityKey", out _));
		Assert.False(InstanceIdRule.TryValidateEntityKey("a/b", "entityKey", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Reason_NamesTheFieldAndNeverRepeatsTheValue()
	{
		string[] values = ["a/SECRETTOKEN", "SECRETTOKEN\u0007", new string('S', 300) + "SECRETTOKEN", "@SECRETTOKEN@"];

		foreach (string value in values)
		{
			Assert.False(InstanceIdRule.TryValidate(value, FIELD, out string? reason));
			Assert.NotNull(reason);
			Assert.Contains(FIELD, reason, StringComparison.Ordinal);
			Assert.DoesNotContain("SECRETTOKEN", reason, StringComparison.Ordinal);
			Assert.DoesNotContain('\u0007', reason);
		}

		Assert.False(InstanceIdRule.TryValidateEntityName("SECRETTOKEN@", "entityName", out string? nameReason));
		Assert.DoesNotContain("SECRETTOKEN", nameReason, StringComparison.Ordinal);
		Assert.False(InstanceIdRule.TryValidateEntityKey("SECRETTOKEN/", "entityKey", out string? keyReason));
		Assert.DoesNotContain("SECRETTOKEN", keyReason, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ThrowIfInvalid_ARefusedValue_ThrowsAnArgumentExceptionNamingTheParameter()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => InstanceIdRule.ThrowIfInvalid("a/SECRETTOKEN", "instanceId"));

		Assert.Equal("instanceId", exception.ParamName);
		Assert.DoesNotContain("SECRETTOKEN", exception.Message, StringComparison.Ordinal);
		Assert.Throws<ArgumentException>(() => InstanceIdRule.ThrowIfInvalid(null, "instanceId"));
		InstanceIdRule.ThrowIfInvalid("order:2026_07-1@x", "instanceId");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsAllowed_AcceptsLettersMarksDecimalDigitsAndTheFourSeparatorsOnly()
	{
		foreach (string allowed in new[] { "A", "z", "ǅ", "ʰ", "א", "́", "ः", "⃝", "0", "٣", "-", "_", ":", "@" })
		{
			Assert.True(InstanceIdRule.IsAllowed(Rune.GetRuneAt(allowed, 0)), $"U+{Rune.GetRuneAt(allowed, 0).Value:X4} was refused");
		}

		foreach (string refused in new[] { ".", "/", "\\", "%", " ", "\t", "\u0085", "\u007f", "²", "Ⅰ", "+", "=", "#", "?", "\U0001F600", "�" })
		{
			Assert.False(InstanceIdRule.IsAllowed(Rune.GetRuneAt(refused, 0)), $"U+{Rune.GetRuneAt(refused, 0).Value:X4} was accepted");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MaximumLength_Is255()
	{
		Assert.Equal(255, InstanceIdRule.MAXIMUM_LENGTH);
	}
}
