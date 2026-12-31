// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Numerics;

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
	{
		Assert.Equal(new Settings("a", null, 3), SerializationAssert.Value<Settings>("name: \"a\""));
	}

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
		Wrap chain = new();
		for (int index = 0; index < 10; index++)
		{
			chain = new Wrap { Inner = chain };
		}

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
}
