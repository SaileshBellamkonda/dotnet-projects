// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Proves <see cref="CanonicalJson"/> writes RFC 8785 canonical JSON, independent of the host, and refuses what that
/// form cannot hold exactly.
/// </summary>
public sealed class CanonicalJsonTests
{
	[Theory]
	[InlineData(0x0000000000000000UL, "0")]
	[InlineData(0x8000000000000000UL, "0")]
	[InlineData(0x0000000000000001UL, "5e-324")]
	[InlineData(0x8000000000000001UL, "-5e-324")]
	[InlineData(0x7fefffffffffffffUL, "1.7976931348623157e+308")]
	[InlineData(0xffefffffffffffffUL, "-1.7976931348623157e+308")]
	[InlineData(0x4340000000000000UL, "9007199254740992")]
	[InlineData(0xc340000000000000UL, "-9007199254740992")]
	[InlineData(0x4430000000000000UL, "295147905179352830000")]
	[InlineData(0x44b52d02c7e14af5UL, "9.999999999999997e+22")]
	[InlineData(0x44b52d02c7e14af6UL, "1e+23")]
	[InlineData(0x44b52d02c7e14af7UL, "1.0000000000000001e+23")]
	[InlineData(0x444b1ae4d6e2ef4eUL, "999999999999999700000")]
	[InlineData(0x444b1ae4d6e2ef4fUL, "999999999999999900000")]
	[InlineData(0x444b1ae4d6e2ef50UL, "1e+21")]
	[InlineData(0x3eb0c6f7a0b5ed8cUL, "9.999999999999997e-7")]
	[InlineData(0x3eb0c6f7a0b5ed8dUL, "0.000001")]
	[InlineData(0x41b3de4355555553UL, "333333333.3333332")]
	[InlineData(0x41b3de4355555554UL, "333333333.33333325")]
	[InlineData(0x41b3de4355555555UL, "333333333.3333333")]
	[InlineData(0x41b3de4355555556UL, "333333333.3333334")]
	[InlineData(0x41b3de4355555557UL, "333333333.33333343")]
	[InlineData(0xbecbf647612f3696UL, "-0.0000033333333333333333")]
	[InlineData(0x43143ff3c1cb0959UL, "1424953923781206.2")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADouble_WritesTheEcmaScriptForm(ulong bits, string expected)
		=> Assert.Equal(expected, CanonicalJson.Serialize(BitConverter.UInt64BitsToDouble(bits)));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_TheSampleDocumentOfTheStandard_MatchesItsCanonicalForm()
	{
		// The sample of RFC 8785 section 3.2.2, less its first number, which a double does not hold exactly.
		using JsonDocument input = JsonDocument.Parse(
			"""
			{
				"numbers": [1E30, 4.50, 2e-3, 0.000000000000000000000000001],
				"string": "\u20ac$\u000F\u000aA'\u0042\u0022\u005c\\\"\/",
				"literals": [null, true, false]
			}
			""");

		Assert.Equal(
			"""{"literals":[null,true,false],"numbers":[1e+30,4.5,0.002,1e-27],"string":"€$\u000f\nA'B\"\\\\\"/"}""",
			CanonicalJson.Serialize(input.RootElement));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_PropertyNames_SortsThemByUtf16CodeUnit()
	{
		// The names of the sorting example of RFC 8785 section 3.2.3: the surrogate pair sorts before U+FB33.
		Dictionary<string, int> input = new(StringComparer.Ordinal)
		{
			["\u20ac"] = 1,
			["\r"] = 2,
			["\ufb33"] = 3,
			["1"] = 4,
			["\ud83d\ude00"] = 5,
			["\u0080"] = 6,
			["\u00f6"] = 7,
		};

		Assert.Equal(
			"{\"\\r\":2,\"1\":4,\"\u0080\":6,\"\u00f6\":7,\"\u20ac\":1,\"\ud83d\ude00\":5,\"\ufb33\":3}",
			CanonicalJson.Serialize(input));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_EveryControlCharacter_UsesTheShortEscapeWhereThereIsOne()
		=> Assert.Equal(
			"\"\\u0000\\b\\t\\n\\u000b\\f\\r\\u001f\u007f\u2028<>&'+\"",
			CanonicalJson.Serialize("\u0000\b\t\n\u000b\f\r\u001f\u007f\u2028<>&'+"));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnObject_UsesTheEngineConventions()
	{
		var input = new
		{
			Zeta = "last",
			Missing = (string?)null,
			Mode = DayOfWeek.Friday,
			At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			Offset = new DateTimeOffset(2026, 1, 2, 5, 4, 5, TimeSpan.FromHours(2)),
			Amount = 1.50m,
			Nested = new { InnerValue = 1 },
		};

		Assert.Equal(
			"""{"amount":1.5,"at":"2026-01-02T03:04:05Z","mode":"Friday","nested":{"innerValue":1},"offset":"2026-01-02T03:04:05Z","zeta":"last"}""",
			CanonicalJson.Serialize(input));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_Tuples_WriteTheirElements()
	{
		Assert.Equal("""{"item1":1,"item2":"a"}""", CanonicalJson.Serialize((1, "a")));
		Assert.NotEqual(CanonicalJson.Serialize((1, "a")), CanonicalJson.Serialize((2, "a")));
		Assert.NotEqual(CanonicalJson.Serialize(new { Pair = (1, 2) }), CanonicalJson.Serialize(new { Pair = (1, 3) }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_PublicFields_TakePartInTheForm()
	{
		Assert.Equal("""{"label":"x","size":1}""", CanonicalJson.Serialize(new FieldsOnly { Size = 1, Label = "x" }));
		Assert.NotEqual(CanonicalJson.Serialize(new FieldsOnly { Size = 1 }), CanonicalJson.Serialize(new FieldsOnly { Size = 2 }));
		Assert.NotEqual(CanonicalJson.Serialize(new { Item = new FieldsOnly { Size = 1 } }), CanonicalJson.Serialize(new { Item = new FieldsOnly { Size = 2 } }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_UnderATurkishCulture_WritesTheSameText()
	{
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			Assert.Equal("""{"id":1.5,"title":"I"}""", CanonicalJson.Serialize(new { Title = "I", Id = 1.5 }));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_Arrays_KeepTheirOrder()
		=> Assert.Equal("""[3,1,2,[],{}]""", CanonicalJson.Serialize(new object[] { 3, 1, 2, Array.Empty<int>(), new { } }));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_NoValue_WritesNull() => Assert.Equal("null", CanonicalJson.Serialize(null));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_APreSerializedPayload_CanonicalizesItsText()
	{
		Assert.Equal("""{"a":1,"b":2}""", CanonicalJson.Serialize(new PreSerializedPayload("""{ "b": 2, "a": 1 }""")));
		Assert.Equal("null", CanonicalJson.Serialize(new PreSerializedPayload(null)));
	}

	[Theory]
	[InlineData("0.1")]
	[InlineData("-0.1")]
	[InlineData("0.30000000000000004")]
	[InlineData("9007199254740992")]
	[InlineData("10000000000000000")]
	[InlineData("1E30")]
	[InlineData("4.500")]
	[InlineData("-0")]
	[InlineData("0e5")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ANumberADoubleHoldsExactly_IsAccepted(string number)
	{
		using JsonDocument input = JsonDocument.Parse(number);

		Assert.Equal(double.Parse(number, CultureInfo.InvariantCulture), double.Parse(CanonicalJson.Serialize(input.RootElement), CultureInfo.InvariantCulture));
	}

	[Theory]
	[InlineData("9007199254740993")]
	[InlineData("-9007199254740993")]
	[InlineData("333333333.33333329")]
	[InlineData("0.1000000000000000000001")]
	[InlineData("1e400")]
	[InlineData("1e-400")]
	[InlineData("""{"nested":[1,9007199254740993]}""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ANumberADoubleCannotHold_IsRefused(string json)
	{
		using JsonDocument input = JsonDocument.Parse(json);

		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(input.RootElement));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_NumericTypesADoubleCannotHold_AreRefused()
	{
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(9007199254740993L));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new { Value = 0.1234567890123456789m }));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(double.NaN));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(double.PositiveInfinity));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADuplicatePropertyName_IsRefused()
	{
		using JsonDocument input = JsonDocument.Parse("""{"outer":[{"a":1,"b":2,"a":3}]}""");

		ArgumentException exception = Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(input.RootElement));

		Assert.Contains("twice", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnUnpairedSurrogate_IsRefused()
	{
		// Two different texts would otherwise both be written with the replacement character, and so hash alike.
		string high = new('\ud800', 1);
		string low = new('\udc00', 1);

		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(high));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new { Value = $"a{low}b" }));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new Dictionary<string, int>(StringComparer.Ordinal) { [high] = 1 }));
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize('\ud800'));

		using JsonDocument escaped = JsonDocument.Parse("\"\\ud800\"");
		Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(escaped.RootElement));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnUnpairedSurrogateInAJsonNode_IsRefused()
	{
		// A node built from a string or a char is written by the built-in converters, not by the engine's own.
		string marked = "marker-4711\ud800";
		Func<JsonNode?>[] nodes =
		[
			() => JsonValue.Create(marked),
			() => JsonValue.Create('\ud800'),
			() => new JsonObject { ["value"] = marked },
			() => new JsonObject { ["value"] = JsonValue.Create(marked) },
			() => new JsonObject { ["value"] = '\ud800' },
			() => new JsonObject { [marked] = 1 },
			() => new JsonArray(marked),
			() => new JsonArray { JsonValue.Create('\ud800') },
			() => new JsonObject { ["outer"] = new JsonArray { new JsonObject { ["inner"] = marked } } },
			() => JsonNode.Parse("\"marker-4711\\ud800\""),
			() => JsonNode.Parse("{\"value\":\"marker-4711\\ud800\"}"),
			() => JsonNode.Parse("{\"marker-4711\\ud800\":1}"),
		];

		foreach (Func<JsonNode?> node in nodes)
		{
			Assert.Contains("unpaired surrogate", AssertRefusal(() => CanonicalJson.Serialize(node()), "marker-4711").Message, StringComparison.Ordinal);
			AssertRefusal(() => CanonicalJson.Serialize(new { Node = node() }), "marker-4711");
			AssertRefusal(() => CanonicalJson.Serialize(new Dictionary<string, JsonNode?>(StringComparer.Ordinal) { ["key"] = node() }), "marker-4711");
			AssertRefusal(() => CanonicalJson.Serialize(new List<JsonNode?> { node() }), "marker-4711");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AWellFormedJsonNode_IsWritten()
		=> Assert.Equal(
			"{\"a\":[1,\"b\u00e9\"],\"c\":\"\ud83d\ude00\"}",
			CanonicalJson.Serialize(new JsonObject { ["c"] = "\ud83d\ude00", ["a"] = new JsonArray(1, "b\u00e9") }));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADerivedValueInANestedPosition_IsNeverWrittenAsItsBase()
	{
		AssertNeverAlike(new Holder { Item = new Extended(1, 2) }, new Holder { Item = new Extended(1, 3) });
		AssertNeverAlike(new FieldHolder { Item = new Extended(1, 2) }, new FieldHolder { Item = new Extended(1, 3) });
		AssertNeverAlike(new { Items = new List<Plain> { new Extended(1, 2) } }, new { Items = new List<Plain> { new Extended(1, 3) } });
		AssertNeverAlike(new { Items = new Plain[] { new Extended(1, 2) } }, new { Items = new Plain[] { new Extended(1, 3) } });
		AssertNeverAlike(
			new { Items = new Dictionary<string, Plain>(StringComparer.Ordinal) { ["k"] = new Extended(1, 2) } },
			new { Items = new Dictionary<string, Plain>(StringComparer.Ordinal) { ["k"] = new Extended(1, 3) } });
		AssertNeverAlike(new Holder { Item = new Extended(1, 2) }, new Holder { Item = new Plain(1) });
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnImplementationHeldByItsInterface_IsNeverWrittenAsTheInterface()
		=> AssertNeverAlike(new { Item = (IShape)new Square(1, 2) }, new { Item = (IShape)new Square(1, 3) });

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADerivedValueWithMembersTheDeclaredTypeLacks_IsRefusedWithoutNamingAnything()
	{
		ArgumentException property = Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new Holder { Item = new Extended(1, 2) }));
		ArgumentException deeper = Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(new ObjectHolder { Value = new Holder { Item = new Extended(1, 2) } }));
		ArgumentException dictionary = Assert.Throws<ArgumentException>(() => CanonicalJson.Serialize(
			new Dictionary<string, object> { ["k"] = new List<Plain> { new Extended(1, 2) } }));

		foreach (ArgumentException exception in new[] { property, deeper, dictionary })
		{
			Assert.DoesNotContain("Extended", exception.ToString(), StringComparison.Ordinal);
			Assert.DoesNotContain("Item", exception.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADerivedValueWithNoMembersBeyondTheDeclaredType_IsAccepted()
	{
		Assert.Equal("""{"item":{"a":1}}""", CanonicalJson.Serialize(new Holder { Item = new Alias(1) }));
		Assert.Equal("""{"item":{"size":3}}""", CanonicalJson.Serialize(new { Item = (IShape)new Flat(3) }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnObjectCycle_IsRefusedWithoutHanging()
	{
		Node first = new();
		Node second = new() { Other = first, Another = first };
		first.Other = second;
		first.Another = second;

		Assert.ThrowsAny<Exception>(() => CanonicalJson.Serialize(first));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnExactTypeMember_IsAccepted()
	{
		Assert.Equal("""{"item":{"a":1}}""", CanonicalJson.Serialize(new Holder { Item = new Plain(1) }));
		Assert.Equal("""{"item":{"a":1,"extra":2}}""", CanonicalJson.Serialize(new ExactHolder { Item = new Extended(1, 2) }));
		Assert.Equal("""[{"a":1}]""", CanonicalJson.Serialize(new List<Plain> { new(1) }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_CollectionAndDictionaryInterfaces_AreAccepted()
	{
		Assert.Equal("""{"a":[{"extra":2}],"b":[{"extra":3}]}""", CanonicalJson.Serialize(new Collections
		{
			A = new List<Sealed> { new(2) },
			B = new Sealed[] { new(3) },
		}));
		Assert.Equal("""{"c":{"k":{"extra":4}},"d":{"k":{"extra":5}}}""", CanonicalJson.Serialize(new Dictionaries
		{
			C = new Dictionary<string, Sealed>(StringComparer.Ordinal) { ["k"] = new(4) },
			D = new Dictionary<string, Sealed>(StringComparer.Ordinal) { ["k"] = new(5) },
		}));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnObjectMember_WritesItsRuntimeType()
		=> Assert.Equal("""{"value":{"a":1,"extra":2}}""", CanonicalJson.Serialize(new ObjectHolder { Value = new Extended(1, 2) }));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ConfiguredPolymorphism_IsAccepted()
	{
		Assert.Equal("""{"shape":{"$type":"circle","radius":2}}""", CanonicalJson.Serialize(new PolymorphicHolder { Shape = new Circle(2) }));
		Assert.Equal("""[{"$type":"circle","radius":2}]""", CanonicalJson.Serialize(new List<Shape> { new Circle(2) }));
		AssertNeverAlike(new PolymorphicHolder { Shape = new Circle(2) }, new PolymorphicHolder { Shape = new Circle(3) });
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AValueThatWouldFallBackToItsBase_IsRefused()
	{
		Assert.Equal("""{"item":{"$type":"listed","a":1}}""", CanonicalJson.Serialize(new { Item = (Fallback)new Listed(1) }));
		AssertRefusal(() => CanonicalJson.Serialize(new { Item = (Fallback)new Unlisted(1, 2) }), nameof(Unlisted), "extra");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADerivedRecordWithASealedRecordList_IsAccepted()
		=> Assert.Equal(
			"""{"lines":[{"quantity":2,"sku":"book"}],"tag":"x"}""",
			CanonicalJson.Serialize(new OrderLike { Tag = "x", Lines = [new("book", 2)] }));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ARefusedNumber_IsNotInTheException()
	{
		using JsonDocument input = JsonDocument.Parse("""{"marker-name":9007199254740993}""");

		ArgumentException exception = AssertRefusal(() => CanonicalJson.Serialize(input.RootElement), "9007199254740993", "marker-name");

		Assert.Contains("Pass it as a string", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADuplicateName_IsNotInTheException()
	{
		using JsonDocument input = JsonDocument.Parse("""{"marker-name":1,"marker-name":2}""");

		ArgumentException exception = AssertRefusal(() => CanonicalJson.Serialize(input.RootElement), "marker-name");

		Assert.Contains("twice", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ARefusedValueUnderADictionaryKey_LeavesTheKeyOutOfTheException()
	{
		Node cycle = new();
		cycle.Other = cycle;

		AssertRefusal(
			() => CanonicalJson.Serialize(new Dictionary<string, Node>(StringComparer.Ordinal) { ["marker-key"] = cycle }),
			"marker-key",
			nameof(Node.Other));
		AssertRefusal(
			() => CanonicalJson.Serialize(new Dictionary<string, ListedShape>(StringComparer.Ordinal) { ["marker-key"] = new UnlistedShape() }),
			"marker-key",
			nameof(UnlistedShape));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnObjectCycle_LeavesPropertyNamesOutOfTheException()
	{
		Node first = new();
		Node second = new() { Other = first };
		first.Other = second;

		AssertRefusal(() => CanonicalJson.Serialize(first), nameof(Node.Other), nameof(Node.Another));
	}

	[Theory]
	[InlineData("""{"marker-4711": tru}""")]
	[InlineData("marker-4711")]
	[InlineData("""{"marker-4711":""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AMalformedPreSerializedPayload_IsNotInTheException(string text)
		=> AssertRefusal(() => CanonicalJson.Serialize(new PreSerializedPayload(text)), "marker-4711");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnUnpairedSurrogateInAParsedDocument_LeavesTheSerializersMessageOut()
	{
		using JsonDocument inString = JsonDocument.Parse("\"marker-4711\\ud800\"");
		using JsonDocument inName = JsonDocument.Parse("{\"marker-4711\\ud800\":1}");
		using JsonDocument held = JsonDocument.Parse("\"marker-4711\\ud800\"");

		AssertRefusal(() => CanonicalJson.Serialize(inString.RootElement), "marker-4711", "d800");
		AssertRefusal(() => CanonicalJson.Serialize(inName.RootElement), "marker-4711", "d800");
		AssertRefusal(() => CanonicalJson.Serialize(new { Value = held.RootElement }), "marker-4711", "d800");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AnUnpairedSurrogateInAString_LeavesTheValueAndTheKeyOut()
	{
		string marked = "marker-4711\ud800";

		AssertRefusal(() => CanonicalJson.Serialize(new { Value = marked }), "marker-4711");
		AssertRefusal(() => CanonicalJson.Serialize(new Dictionary<string, int>(StringComparer.Ordinal) { [marked] = 1 }), "marker-4711");
		AssertRefusal(() => CanonicalJson.Serialize(new Dictionary<string, string>(StringComparer.Ordinal) { ["marker-key"] = marked }), "marker-key", "marker-4711");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ASequenceThatCanBeReadOnce_IsWrittenAsItsList()
	{
		Assert.Equal("[1,2]", CanonicalJson.Serialize(Once(1, 2)));
		Assert.Equal("""{"b":[{"extra":2}]}""", CanonicalJson.Serialize(new Collections { B = Once(new Sealed(2)) }));
		Assert.Equal("""{"items":[1,2]}""", CanonicalJson.Serialize(new { Items = Once(1, 2) }));
		Assert.Equal("""{"value":[1,2]}""", CanonicalJson.Serialize(new ObjectHolder { Value = Once(1, 2) }));
		Assert.Equal("[[1],[2]]", CanonicalJson.Serialize(new List<IEnumerable<int>> { Once(1), Once(2) }));
		Assert.Equal("""{"k":[1]}""", CanonicalJson.Serialize(new Dictionary<string, IEnumerable<int>>(StringComparer.Ordinal) { ["k"] = Once(1) }));

		using BlockingCollection<int> queue = [1, 2];
		queue.CompleteAdding();
		Assert.Equal("""{"items":[1,2]}""", CanonicalJson.Serialize(new { Items = queue.GetConsumingEnumerable(TestContext.Current.CancellationToken) }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AGetter_IsReadOnce()
		=> Assert.Equal("""{"reads":1}""", CanonicalJson.Serialize(new Counted()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ADerivedValueInASequenceThatCanBeReadOnce_IsRefused()
		=> AssertRefusal(() => CanonicalJson.Serialize(new { Items = Once<Plain>(new Extended(1, 2)) }), nameof(Extended));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_TwoMembersThatBecomeOneName_AreRefusedWithoutNamingAnything()
		=> AssertRefusal(() => CanonicalJson.Serialize(new Colliding()), nameof(Colliding), "marker");

	[Theory]
	[InlineData(typeof(InvalidOperationException))]
	[InlineData(typeof(ArgumentException))]
	[InlineData(typeof(NotSupportedException))]
	[InlineData(typeof(FormatException))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_AGetterOrSequenceThatThrows_IsRefusedWithoutItsMessage(Type thrown)
	{
		Exception failure = (Exception)Activator.CreateInstance(thrown, "marker-4711")!;

		AssertRefusal(() => CanonicalJson.Serialize(new Failing(failure)), "marker-4711");
		AssertRefusal(() => CanonicalJson.Serialize(new { Items = Fail(failure) }), "marker-4711");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_ATypesOwnSerializingCallback_StillRuns()
		=> Assert.Equal("""{"name":"A"}""", CanonicalJson.Serialize(new Normalizing { Name = "a" }));

	private static IEnumerable<T> Once<T>(params T[] items)
	{
		return Drain(new Queue<T>(items));

		static IEnumerable<T> Drain(Queue<T> queue)
		{
			while (queue.TryDequeue(out T? item))
			{
				yield return item;
			}
		}
	}

	private static IEnumerable<int> Fail(Exception failure)
	{
		yield return 1;
		throw failure;
	}

	private static ArgumentException AssertRefusal(Action write, params string[] absent)
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(write);

		Assert.Null(exception.InnerException);
		foreach (string marker in absent)
		{
			Assert.DoesNotContain(marker, exception.ToString(), StringComparison.OrdinalIgnoreCase);
		}

		return exception;
	}

	private static void AssertNeverAlike(object first, object second)
	{
		string? left = TrySerialize(first);
		string? right = TrySerialize(second);

		// Either behaviour keeps two different values apart: different text, or a refusal.
		Assert.True(left is null || right is null || !string.Equals(left, right, StringComparison.Ordinal), $"Both values were written as {left}.");
	}

	private static string? TrySerialize(object value)
	{
		try
		{
			return CanonicalJson.Serialize(value);
		}
		catch (ArgumentException)
		{
			return null;
		}
	}

	private sealed class FieldsOnly
	{
		public int Size;

		public string? Label;
	}

	private record Plain(int A);

	private sealed record Extended(int A, int Extra) : Plain(A);

	private sealed record Alias(int A) : Plain(A);

	private sealed record Flat(int Size) : IShape;

	private sealed class Node
	{
		public Node? Other { get; set; }

		public Node? Another { get; set; }
	}

	private sealed class Holder
	{
		public Plain? Item { get; init; }
	}

	private sealed class FieldHolder
	{
		public Plain? Item;
	}

	private sealed class ExactHolder
	{
		public Extended? Item { get; init; }
	}

	private sealed class ObjectHolder
	{
		public object? Value { get; init; }
	}

	private sealed record Sealed(int Extra);

	private sealed class Collections
	{
		public IReadOnlyList<Sealed>? A { get; init; }

		public IEnumerable<Sealed>? B { get; init; }
	}

	private sealed class Dictionaries
	{
		public IReadOnlyDictionary<string, Sealed>? C { get; init; }

		public IDictionary<string, Sealed>? D { get; init; }
	}

	private interface IShape
	{
		int Size { get; }
	}

	private sealed record Square(int Size, int Extra) : IShape;

	[JsonPolymorphic]
	[JsonDerivedType(typeof(Circle), "circle")]
	private abstract record Shape;

	private sealed record Circle(int Radius) : Shape;

	[JsonPolymorphic]
	[JsonDerivedType(typeof(ListedShape), "listed")]
	private record ListedShape;

	private sealed record UnlistedShape : ListedShape;

	[JsonPolymorphic(UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FallBackToBaseType)]
	[JsonDerivedType(typeof(Listed), "listed")]
	private record Fallback(int A);

	private sealed record Listed(int A) : Fallback(A);

	private sealed record Unlisted(int A, int Extra) : Fallback(A);

	private sealed class PolymorphicHolder
	{
		public Shape? Shape { get; init; }
	}

	private abstract record TaggedInput
	{
		public string? Tag { get; init; }
	}

	private sealed record OrderLike : TaggedInput
	{
		public IReadOnlyList<LineLike> Lines { get; init; } = [];
	}

	private sealed record LineLike(string Sku, int Quantity);

	private sealed class Counted
	{
		private int _reads;

		public int Reads => ++_reads;
	}

	private sealed class Colliding
	{
		public int MarkerName { get; init; }

		[JsonPropertyName("markerName")]
		public int Other { get; init; }
	}

	private sealed class Failing(Exception failure)
	{
		[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "The getter that fails is what the test is about.")]
		public string Value => throw failure;
	}

	private sealed class Normalizing : IJsonOnSerializing
	{
		public string? Name { get; set; }

		public void OnSerializing() => Name = Name?.ToUpperInvariant();
	}
}
