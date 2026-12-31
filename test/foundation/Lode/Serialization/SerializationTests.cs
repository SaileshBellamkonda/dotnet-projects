// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;
using System.Numerics;
using System.Reflection;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Tests of typed reading and writing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SerializationTests
{
	/// <summary>Primitive members round-trip under camel-case keys.</summary>
	[Fact]
	[Trait("Case", "TC-SER-001")]
	public void Primitives_ShouldRoundTrip()
	{
		Scalars value = new(true, -5, 1L << 40, BigInteger.Pow(10, 30), 19.90m, 0.5, 1.5f, "a b");

		string text = SerializationAssert.Compact(value);

		Assert.StartsWith("b:true;i:-5;l:1099511627776;big:1000000000000000000000000000000;m:19.90;d:0.5;f:1.5;s:", text, StringComparison.Ordinal);
		Assert.Equal(value, SerializationAssert.RoundTrip(value));
	}

	/// <summary>Typed value members round-trip and keep their text.</summary>
	[Fact]
	[Trait("Case", "TC-SER-002")]
	public void TypedValues_ShouldRoundTrip()
	{
		Typed value = new(
			[1, 2],
			new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.FromHours(2)),
			new DateOnly(2026, 12, 12),
			new TimeOnly(9, 30),
			TimeSpan.FromMinutes(90),
			Guid.Parse("6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11"),
			IPAddress.Parse("2001:db8::1"),
			new Uri("HTTPS://Example.com/a%20b", UriKind.Absolute));

		string text = SerializationAssert.Compact(value);
		Typed read = SerializationAssert.RoundTrip(value);

		Assert.Equal("data:b\"AQI=\";at:2026-12-12T09:30:00+02:00;day:2026-12-12;opens:09:30:00;span:1h30min;id:@uuid(\"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11\");host:@ip(\"2001:db8::1\");home:@uri(\"HTTPS://Example.com/a%20b\")", text);
		Assert.Equal(value.Data, read.Data);
		Assert.Equal(value with { Data = read.Data }, read);
		Assert.Equal("HTTPS://Example.com/a%20b", read.Home.OriginalString);
	}

	/// <summary>A number without a fraction is written with a tag and a non-finite one as a Float.</summary>
	[Fact]
	[Trait("Case", "TC-SER-003")]
	public void NumbersWithoutAFraction_ShouldKeepTheirKind()
	{
		Assert.Equal("v:@decimal(\"3\")", SerializationAssert.Compact(new Holder<double>(3)));
		Assert.Equal("v:@decimal(\"3\")", SerializationAssert.Compact(new Holder<decimal>(3)));
		Assert.Equal("v:@f64(\"inf\")", SerializationAssert.Compact(new Holder<double>(double.PositiveInfinity)));
		Assert.Equal(double.PositiveInfinity, SerializationAssert.RoundTrip(new Holder<double>(double.PositiveInfinity)).V);
	}

	/// <summary>An Integer binds a floating member only when exact.</summary>
	[Fact]
	[Trait("Case", "TC-SER-004")]
	public void Integer_ShouldBindAFloatingMemberWhenExact()
	{
		Assert.Equal(3d, SerializationAssert.Value<Holder<double>>("v: 3").V);
		Assert.Equal(3f, SerializationAssert.Value<Holder<float>>("v: 3").V);
		Assert.Equal(3m, SerializationAssert.Value<Holder<decimal>>("v: 3").V);
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<double>>("v: 9007199254740993"));
	}

	/// <summary>A value of another kind or range is GBLD0308 at the value.</summary>
	[Fact]
	[Trait("Case", "TC-SER-005")]
	public void ValueThatDoesNotFit_ShouldBeRejected()
	{
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<int>>("v: \"1\""));
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<int>>("v: 1.0"));
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<byte>>("v: 256"));
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<TimeSpan>>("v: \"30s\""));
		Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<int>>("v: null"));
	}

	/// <summary>Every missing and unknown member is reported.</summary>
	[Fact]
	[Trait("Case", "TC-SER-006")]
	public void MissingAndUnknownMembers_ShouldAllBeReported()
	{
		Assert.Equal([("GBLD0505", 1, 1)], SerializationAssert.Errors<Settings>("port: 1"));
		Assert.Equal([("GBLD0506", 2, 1)], SerializationAssert.Errors<Settings>("name: \"a\"\nnmae: \"b\""));
		Assert.Equal([("GBLD0505", 1, 1), ("GBLD0506", 1, 1)], SerializationAssert.Errors<Settings>("Name: \"a\"").Order());
	}

	/// <summary>Absent optional members take null or their default.</summary>
	[Fact]
	[Trait("Case", "TC-SER-007")]
	public void AbsentMembers_ShouldTakeTheirDefaults()
		=> Assert.Equal(new Settings("a", null, 3), SerializationAssert.Value<Settings>("name: \"a\""));

	/// <summary>Lists and dictionaries bind and write the same data.</summary>
	[Fact]
	[Trait("Case", "TC-SER-008")]
	public void ListsAndDictionaries_ShouldRoundTrip()
	{
		Collections value = SerializationAssert.Value<Collections>("a: [1, 2]\nl: []\nm: {x: 1; \"y z\": 2}");

		Assert.Equal([1, 2], value.A);
		Assert.Empty(value.L);
		Assert.Equal(2, value.M["y z"]);
		Assert.Equal("a:[1,2];l:[];m:{x:1;\"y z\":2}", SerializationAssert.Compact(value));
	}

	/// <summary>A binding failure carries its path.</summary>
	[Fact]
	[Trait("Case", "TC-SER-009")]
	public void BindingFailure_ShouldCarryThePath()
	{
		LodeDeserializeResult<Router> result = SerializationAssert.Read<Router>("routes: [{path: 1}]");

		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(("GBLD0308", "routes[0].path"), (diagnostic.Code, diagnostic.Path));
		Assert.Null(result.Value);
	}

	/// <summary>A type without metadata fails instead of being reflected.</summary>
	[Fact]
	[Trait("Case", "TC-SER-010")]
	public void TypeWithoutMetadata_ShouldFail()
	{
		HandContext context = new();

		Assert.Null(context.GetTypeInfo<Triangle>());
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Triangle(1), context)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Deserialize<Triangle>("a: 1"u8, context)));
	}

	/// <summary>The limits of the options apply to a typed read.</summary>
	[Fact]
	[Trait("Case", "TC-SER-011")]
	public void Limits_ShouldApplyWhileBinding()
	{
		Assert.Equal("GBLD0010", Assert.Single(SerializationAssert.Errors<Holder<string>>("name: \"abc\"", new LodeSerializerOptions { Limits = new LodeLimits { MaxDocumentBytes = 4 } })).Code);
		Assert.Equal("GBLD0011", Assert.Single(SerializationAssert.Errors<Collections>("a: []", new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 1 } })).Code);
	}

	/// <summary>A cycle or an endless chain of newtypes ends at the depth limit.</summary>
	[Fact]
	[Trait("Case", "TC-SER-011")]
	public void Newtypes_ShouldNotRecurseWithoutABound()
	{
		HandContext context = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 4 } });
		Wrap cycle = new();
		cycle.Inner = cycle;
		Wrap chain = Nested(10);

		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(cycle, context)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(chain, context)));
	}

	/// <summary>A collection deeper than the limit, or a null member that is not nullable, is not written.</summary>
	[Fact]
	[Trait("Case", "TC-SER-011")]
	public void ValueThatCannotBeWritten_ShouldThrow()
	{
		HandContext context = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 1 } });

		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Collections([], [], []), context)));
		// A null where the type forbids it is what this test writes.
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Route(null!), new HandContext())));
	}

	/// <summary>What a constructor of a bound type throws is not turned into a diagnostic.</summary>
	[Fact]
	[Trait("Case", "TC-SER-009")]
	public void ExceptionOfAConstructor_ShouldPropagate()
	{
		HandContext context = new();

		Assert.IsType<ArgumentOutOfRangeException>(Record.Exception(() => LodeSerializer.Deserialize<Guarded>("v: 0"u8, context)));
	}

	/// <summary>Enum values bind and write as their member names.</summary>
	/// <param name="nullable">The text of the nullable member.</param>
	[Theory]
	[Trait("Case", "TC-SER-012")]
	[InlineData("null")]
	[InlineData("\"Red\"")]
	public void Enums_ShouldBeTheirMemberNames(string nullable)
	{
		string text = $"c:\"DarkBlue\";n:{nullable};l:[\"Red\",\"DarkBlue\"];m:{{x:\"Red\"}}";

		Paint value = SerializationAssert.Value<Paint>(text);

		Assert.Equal(Color.DarkBlue, value.C);
		Assert.Equal([Color.Red, Color.DarkBlue], value.L);
		Assert.Equal(text, SerializationAssert.Compact(value));
	}

	/// <summary>A number or a name that no member has is GBLD0308 at the value.</summary>
	/// <param name="member">The document.</param>
	/// <param name="column">The column of the value.</param>
	[Theory]
	[Trait("Case", "TC-SER-013")]
	[InlineData("c: 0; n: null; l: []; m: {}", 4)]
	[InlineData("c: \"Green\"; n: null; l: []; m: {}", 4)]
	[InlineData("c: \"darkblue\"; n: null; l: []; m: {}", 4)]
	[InlineData("c: \"\"; n: null; l: []; m: {}", 4)]
	[InlineData("c: \"1\"; n: null; l: []; m: {}", 4)]
	[InlineData("c: \"Red, DarkBlue\"; n: null; l: []; m: {}", 4)]
	[InlineData("n: \"red\"; c: \"Red\"; l: []; m: {}", 4)]
	[InlineData("l: [\"Red\", 1]; c: \"Red\"; n: null; m: {}", 12)]
	[InlineData("m: {x: \"Green\"}; c: \"Red\"; n: null; l: []", 8)]
	public void TextThatNamesNoMember_ShouldBeRejected(string member, int column)
		=> Assert.Equal([("GBLD0308", 1, column)], SerializationAssert.Errors<Paint>(member));

	/// <summary>A value that no member names is not written.</summary>
	[Fact]
	[Trait("Case", "TC-SER-014")]
	public void ValueWithoutAName_ShouldNotBeWritten()
	{
		HandContext context = new();
		Paint[] values =
		[
			new((Color)7, null, [], []),
			new(Color.Red, (Color)7, [], []),
			new(Color.Red, null, [(Color)7], []),
			new(Color.Red, null, [], new() { ["x"] = (Color)7 }),
		];

		Assert.All(values, value => Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(value, context))));
	}

	/// <summary>Two names of one value are both read, and the first declared is written.</summary>
	[Fact]
	[Trait("Case", "TC-SER-015")]
	public void Aliases_ShouldReadAndWriteTheFirstName()
	{
		Assert.Equal(Mode.On, SerializationAssert.Value<Holder<Mode>>("v: \"On\"").V);
		Assert.Equal(Mode.On, SerializationAssert.Value<Holder<Mode>>("v: \"Enabled\"").V);
		Assert.Equal("v:\"On\"", SerializationAssert.Compact(new Holder<Mode>(Mode.Enabled)));
	}

	/// <summary>A char binds a String of one code unit.</summary>
	[Fact]
	[Trait("Case", "TC-SER-016")]
	public void Chars_ShouldBeStringsOfOneCodeUnit()
	{
		Chars value = SerializationAssert.Value<Chars>("c: \"a\"; n: null; l: [\"é\", \"\\\"\"]; m: {x: \"\\u0000\"}");

		Assert.Equal('a', value.C);
		Assert.Null(value.N);
		Assert.Equal(['é', '"'], value.L);
		Assert.Equal('\0', value.M["x"]);
		Chars again = SerializationAssert.RoundTrip(value);
		Assert.Equal((value.C, value.N, value.M["x"]), (again.C, again.N, again.M["x"]));
		Assert.Equal(value.L, again.L);
	}

	/// <summary>Any other value is GBLD0308 for a char.</summary>
	/// <param name="text">The value.</param>
	[Theory]
	[Trait("Case", "TC-SER-017")]
	[InlineData("\"\"")]
	[InlineData("\"ab\"")]
	[InlineData("\"\\u{1F600}\"")]
	[InlineData("\"e\\u0301\"")]
	[InlineData("97")]
	[InlineData("null")]
	public void OtherValue_ShouldNotBeAChar(string text)
		=> Assert.Equal([("GBLD0308", 1, 4)], SerializationAssert.Errors<Holder<char>>("v: " + text));

	/// <summary>A code unit that has no text is GBLD0310 on writing.</summary>
	/// <param name="code">The code unit.</param>
	[Theory]
	[Trait("Case", "TC-SER-018")]
	[InlineData(0xD800)]
	[InlineData(0xDC00)]
	[InlineData(0xFFFF)]
	public void CharWithoutText_ShouldNotBeWritten(int code)
	{
		HandContext context = new();
		Holder<char> value = new((char)code);
		ArrayBufferWriter<byte> output = new();

		bool written = new LodeWriter(output).TryWrite(LodeSerializer.SerializeToNode(value, context), out LodeDiagnostic? diagnostic);
		Exception? exception = Record.Exception(() => LodeSerializer.Serialize(value, context));

		Assert.False(written);
		Assert.Equal(("GBLD0310", 0, 0, -1), (diagnostic?.Code, diagnostic?.Line, diagnostic?.Column, diagnostic?.ByteOffset));
		Assert.Equal(0, output.WrittenCount);
		Assert.StartsWith("GBLD0310", Assert.IsType<InvalidOperationException>(exception).Message, StringComparison.Ordinal);
	}

	/// <summary>A DateTime is the UTC instant of a Timestamp.</summary>
	/// <param name="text">The Timestamp.</param>
	/// <param name="expected">The instant in UTC, in the round-trip format.</param>
	[Theory]
	[Trait("Case", "TC-SER-019")]
	[InlineData("2026-12-12T09:30:00Z", "2026-12-12T09:30:00.0000000Z")]
	[InlineData("2026-12-12T09:30:00.1234567+02:00", "2026-12-12T07:30:00.1234567Z")]
	[InlineData("2026-12-12T23:00:00-02:00", "2026-12-13T01:00:00.0000000Z")]
	public void DateTime_ShouldReadAsUtc(string text, string expected)
	{
		Instants value = SerializationAssert.Value<Instants>($"a: {text}; b: null");

		Assert.Equal(DateTimeKind.Utc, value.A.Kind);
		Assert.Equal(expected, value.A.ToString("O", CultureInfo.InvariantCulture));
		Assert.Null(value.B);
	}

	/// <summary>The first and last instants bind and write back.</summary>
	/// <param name="text">The Timestamp.</param>
	/// <param name="ticks">The ticks expected.</param>
	[Theory]
	[Trait("Case", "TC-SER-020")]
	[InlineData("0001-01-01T00:00:00Z", 0L)]
	[InlineData("9999-12-31T23:59:59.9999999Z", 3155378975999999999L)]
	public void DateTimeEdges_ShouldRoundTrip(string text, long ticks)
	{
		Holder<DateTime> value = SerializationAssert.Value<Holder<DateTime>>("v: " + text);

		Assert.Equal((ticks, DateTimeKind.Utc), (value.V.Ticks, value.V.Kind));
		Assert.Equal("v:" + text, SerializationAssert.Compact(value));
	}

	/// <summary>The reader rejects an instant outside the range before binding.</summary>
	/// <param name="text">The Timestamp.</param>
	[Theory]
	[Trait("Case", "TC-SER-020")]
	[InlineData("0001-01-01T00:00:00+01:00")]
	[InlineData("9999-12-31T23:00:00-02:00")]
	public void DateTimeOutsideTheRange_ShouldBeRejected(string text)
		=> Assert.Equal("GBLD0116", Assert.Single(SerializationAssert.Errors<Holder<DateTime>>("v: " + text)).Code);

	/// <summary>A Utc and a Local value of one instant write the same literal; an Unspecified one is not written.</summary>
	[Fact]
	[Trait("Case", "TC-SER-021")]
	public void DateTimeKinds_ShouldDecideHowTheValueIsWritten()
	{
		DateTime utc = new(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc);
		DateTime unknown = new(2026, 12, 12, 9, 30, 0, DateTimeKind.Unspecified);
		HandContext context = new();

		Assert.Equal("v:2026-12-12T09:30:00Z", SerializationAssert.Compact(new Holder<DateTime>(utc)));
		Assert.Equal("v:2026-12-12T09:30:00Z", SerializationAssert.Compact(new Holder<DateTime>(utc.ToLocalTime())));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Holder<DateTime>(unknown), context)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Holder<DateTime?>(unknown), context)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Holder<List<DateTime>>([unknown]), context)));
	}

	/// <summary>Sets bind from lists and write in enumeration order.</summary>
	[Fact]
	[Trait("Case", "TC-SER-022")]
	public void Sets_ShouldBeLists()
	{
		Sets value = SerializationAssert.Value<Sets>("a: [3, 1, 2]; b: [\"x\", \"X\"]; c: []");

		Assert.True(value.A.SetEquals([1, 2, 3]));
		Assert.Equal(2, value.B.Count);
		Assert.Empty(value.C);
		Assert.Equal($"a:[{string.Join(',', value.A)}];b:[{string.Join(',', value.B.Select(x => $"\"{x}\""))}];c:[]", SerializationAssert.Compact(value));
	}

	/// <summary>A second equal element is GBLD0308.</summary>
	[Fact]
	[Trait("Case", "TC-SER-023")]
	public void DuplicateElement_ShouldBeRejected()
	{
		Assert.Equal([("GBLD0308", 1, 8)], SerializationAssert.Errors<Holder<HashSet<int>>>("v: [1, 1]"));
		Assert.Equal([("GBLD0308", 1, 10)], SerializationAssert.Errors<Holder<ISet<string>>>("v: [\"a\", \"a\"]"));
		Assert.Equal([("GBLD0308", 1, 10)], SerializationAssert.Errors<Holder<HashSet<decimal>>>("v: [1.0, 1.00]"));
		Assert.Equal([("GBLD0308", 1, 32)], SerializationAssert.Errors<Holder<HashSet<DateTimeOffset>>>("v: [2026-12-12T10:00:00+01:00, 2026-12-12T09:00:00Z]"));
	}

	/// <summary>Only the types that generated code names are hidden.</summary>
	[Fact]
	[Trait("Case", "TC-SER-046")]
	public void ExportedTypes_ShouldHideOnlyWhatGeneratedCodeNames()
	{
		// Act
		string[] hidden = [.. typeof(LodeSerializer).Assembly.GetExportedTypes()
			.Where(t => t.GetCustomAttribute<EditorBrowsableAttribute>() is { State: EditorBrowsableState.Never })
			.Select(t => t.Name)
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(
			[
				"KeyConverters",
				"LodeKeyInfo`1",
				"LodeMemberValues",
				"LodeMember`1",
				"LodeMetadata",
				"LodeRegistryEntry",
				"LodeTag",
				"LodeTagSwitch",
				"PrimitiveConverters",
			],
			hidden);
	}

	private static Wrap Nested(int depth)
	{
		Wrap chain = new();
		for (int index = 0; index < depth; index++)
		{
			chain = new Wrap { Inner = chain };
		}

		return chain;
	}
}
