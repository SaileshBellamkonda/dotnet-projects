// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Tests of <see cref="PortDownInputV2.GetInstanceId"/>: the identifier separates runs that must not deduplicate each other.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownInstanceIdTests
{
	private static PortDownInputV2 Input(string? serviceKey = null, params string[] interfaces) =>
		new(new DeviceTargetV2("sw01", "10.0.0.1", ServiceKey: serviceKey), interfaces.Length == 0 ? ["Gi0/1", "Gi0/2"] : interfaces);

	private static string IdOf(string name) =>
		new PortDownInputV2(new DeviceTargetV2(name, "10.0.0.1"), ["Gi0/1"]).GetInstanceId();

	private static string PartOf(string name)
	{
		string id = IdOf(name);
		Assert.StartsWith("nt-port:", id, StringComparison.Ordinal);
		return id["nt-port:".Length..id.LastIndexOf(':')];
	}

	/// <summary>A dry run and a real run of the same interfaces have different identifiers.</summary>
	[Fact]
	public void GetInstanceId_DryRunAndRealRun_Differ()
	{
		// Act & Assert
		Assert.NotEqual(Input().GetInstanceId(), (Input() with { DryRun = true }).GetInstanceId());
	}

	/// <summary>Runs that do other things have different identifiers.</summary>
	[Fact]
	public void GetInstanceId_OtherActions_Differ()
	{
		// Act & Assert
		Assert.NotEqual(Input().GetInstanceId(), (Input() with { Actions = PortDownActions.Diagnose }).GetInstanceId());
	}

	/// <summary>The same device name under another credential domain, the default one included, has another identifier.</summary>
	[Fact]
	public void GetInstanceId_OtherServiceKey_Differs()
	{
		// Act
		string[] ids = [Input().GetInstanceId(), Input("campus").GetInstanceId(), Input("datacenter").GetInstanceId()];

		// Assert
		Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>A blank service key means the default (unkeyed) registration, as a missing one does, so both give the same identifier.</summary>
	/// <param name="serviceKey">A blank service key.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	public void GetInstanceId_BlankServiceKey_IsTheSameAsNone(string serviceKey)
	{
		// Act & Assert
		Assert.Equal(Input().GetInstanceId(), Input(serviceKey).GetInstanceId());
	}

	/// <summary>The order, the letter case and the surrounding spaces of the interfaces do not matter, and the shape of the identifier is stable.</summary>
	[Fact]
	public void GetInstanceId_SameInterfacesWrittenDifferently_IsTheSame()
	{
		// Act
		string id = Input("campus", "Gi0/1", "Gi0/2").GetInstanceId();

		// Assert
		Assert.Equal(id, Input("campus", " gi0/2", "GI0/1 ").GetInstanceId());
		Assert.Matches("^nt-port:sw01:[0-9A-F]{16}$", id);
	}

	/// <summary>Whatever the device is called, the identifier satisfies the instance id rule.</summary>
	/// <param name="name">A device name.</param>
	[Theory]
	[InlineData("r1/a")]
	[InlineData("r1 a")]
	[InlineData("r1.example.net")]
	[InlineData("..")]
	[InlineData("é-1")]
	[InlineData("日本1")]
	[InlineData("r1\ta")]
	[InlineData("r1\\a%b")]
	[InlineData("r1\U0001F600")]
	[InlineData("\U00020000x")]
	[InlineData("")]
	[InlineData("   ")]
	public void GetInstanceId_AnyDeviceName_PassesTheInstanceIdRule(string name)
	{
		// Act
		string id = IdOf(name);

		// Assert
		Assert.True(InstanceIdRule.TryValidate(id, "instanceId", out string? reason), reason);
	}

	/// <summary>A 400-character name is cut so the identifier stays within the 255 characters the rule allows.</summary>
	[Fact]
	public void GetInstanceId_FourHundredCharacterName_IsWithinTheLimit()
	{
		// Act
		string id = IdOf(new string('a', 400));

		// Assert
		Assert.True(id.Length <= InstanceIdRule.MAXIMUM_LENGTH);
		Assert.True(InstanceIdRule.TryValidate(id, "instanceId", out _));
		Assert.Equal(200, PartOf(new string('a', 400)).Length);
	}

	/// <summary>Names that map to the same text still have different identifiers, because the original name is hashed.</summary>
	/// <param name="first">One name.</param>
	/// <param name="second">A name that maps to the same part.</param>
	[Theory]
	[InlineData("r1/a", "r1_a")]
	[InlineData("r1.a", "r1_a")]
	[InlineData("r1/a", "r1.a")]
	[InlineData("r1 a", "r1\ta")]
	[InlineData("\U0001F600", "\U0001F601")]
	[InlineData("r1", "r1 ")]
	public void GetInstanceId_NamesThatMapAlike_Differ(string first, string second)
	{
		// Act
		string a = IdOf(first);
		string b = IdOf(second);

		// Assert
		Assert.NotEqual(a, b);
	}

	/// <summary>The same name always gives the same identifier.</summary>
	[Fact]
	public void GetInstanceId_SameName_IsTheSame()
	{
		// Act & Assert
		Assert.Equal(IdOf("r1/a"), IdOf("r1/a"));
	}

	/// <summary>Letters and digits of any script stay in the name part.</summary>
	/// <param name="name">A name made of allowed characters.</param>
	[Theory]
	[InlineData("é-1")]
	[InlineData("日本1")]
	[InlineData("sw_01:edge@dc-1")]
	public void GetInstanceId_AllowedCharacters_AreKept(string name)
	{
		// Act & Assert
		Assert.StartsWith($"nt-port:{name}:", IdOf(name), StringComparison.Ordinal);
	}

	/// <summary>Each character outside the allowed set becomes one underscore, an astral one (a surrogate pair) included.</summary>
	[Fact]
	public void GetInstanceId_EachDisallowedCharacter_BecomesOneUnderscore()
	{
		// Act & Assert
		Assert.Equal("r1_a_b__", PartOf("r1/a b\U0001F600\U0001F601"));
		Assert.Equal("__", PartOf(".."));
	}

	/// <summary>An empty name gives an empty name part, and a lone surrogate counts as one disallowed character.</summary>
	[Fact]
	public void GetInstanceId_EmptyNameAndLoneSurrogate_GiveTheDocumentedParts()
	{
		// Act & Assert
		Assert.Equal(string.Empty, PartOf(string.Empty));
		Assert.Equal("a_b", PartOf("a\uD800b"));
	}

	/// <summary>The name part holds at most 200 UTF-16 code units: 200 characters fit, the 201st is cut.</summary>
	[Fact]
	public void GetInstanceId_TwoHundredAndTwoHundredAndOneCharacters_CutAtTwoHundred()
	{
		// Act & Assert
		Assert.Equal(new string('a', 200), PartOf(new string('a', 200)));
		Assert.Equal(new string('a', 200), PartOf(new string('a', 201)));
		Assert.NotEqual(IdOf(new string('a', 200)), IdOf(new string('a', 201)));
	}

	/// <summary>The cut falls on a character boundary: a letter outside the basic plane (two code units) that would straddle the limit is dropped whole.</summary>
	[Fact]
	public void GetInstanceId_AstralLetterAtTheLimit_IsNeverSplit()
	{
		// Arrange
		string straddling = new string('a', 199) + "\U00020000";
		string fitting = string.Concat(Enumerable.Repeat("\U00020000", 101));

		// Act
		string straddlingPart = PartOf(straddling);
		string fittingPart = PartOf(fitting);

		// Assert
		Assert.Equal(new string('a', 199), straddlingPart);
		Assert.Equal(string.Concat(Enumerable.Repeat("\U00020000", 100)), fittingPart);
		Assert.All(new[] { straddlingPart, fittingPart }, part => Assert.True(part.EnumerateRunes().All(static rune => rune != Rune.ReplacementChar)));
		Assert.True(InstanceIdRule.TryValidate(IdOf(straddling), "instanceId", out _));
		Assert.True(InstanceIdRule.TryValidate(IdOf(fitting), "instanceId", out _));
	}

	/// <summary>An input without an interface list says so instead of failing inside the computation.</summary>
	[Fact]
	public void GetInstanceId_NullInterfaces_ThrowsInvalidOperation()
	{
		// Arrange
		PortDownInputV2 input = Input() with { Interfaces = null! };

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => input.GetInstanceId());

		// Assert
		Assert.Contains(nameof(PortDownInputV2.Interfaces), failure.Message, StringComparison.Ordinal);
	}
}
