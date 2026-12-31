// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Tests of polymorphic reading and writing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolymorphismTests
{
	/// <summary>A tagged record binds its type.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-001")]
	public void TaggedRecord_ShouldBindItsType()
	{
		Drawing value = SerializationAssert.Value<Drawing>("name: \"wheel\"; shape: @Circle({r: 2.5})");

		Assert.Equal(new Circle(2.5), value.Shape);
	}

	/// <summary>An untagged value takes the default type.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-002")]
	public void UntaggedValue_ShouldTakeTheDefault()
	{
		Assert.Equal(new Pair(new Circle(2.5), new Circle(2.5)), SerializationAssert.Value<Pair>("first: @Circle({r: 2.5}); second: {r: 2.5}"));
	}

	/// <summary>An untagged value without a default is GBLD0307.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-003")]
	public void UntaggedValueWithoutADefault_ShouldBeRejected()
	{
		Assert.Equal([("GBLD0307", 1, 1)], SerializationAssert.Errors<NoDefault>("{x: 1}"));
	}

	/// <summary>An unregistered tag is GBLD0306, or GBLD0305 for unknown tags when they are rejected.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-004")]
	public void UnregisteredTag_ShouldBeRejected()
	{
		Assert.Equal("GBLD0306", Assert.Single(SerializationAssert.Errors<Shape>("@Triangle({a: 1})")).Code);
		Assert.Equal("GBLD0305", Assert.Single(SerializationAssert.Errors<Shape>("@Triangle({a: 1})", new LodeSerializerOptions { RejectUnknownTags = true })).Code);
	}

	/// <summary>A type name in a tag selects nothing.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-005")]
	public void TypeName_ShouldNeverSelectAType()
	{
		Assert.Equal("GBLD0306", Assert.Single(SerializationAssert.Errors<Shape>("@System.Diagnostics.Process({})")).Code);
		Assert.Equal("GBLD0306", Assert.Single(SerializationAssert.Errors<Shape>("@Contoso.Shapes.Circle({r: 1})")).Code);
	}

	/// <summary>A payload has to fit the shape of the type.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-006")]
	public void Payload_ShouldFitTheShape()
	{
		Assert.Equal(new OrderId("A-17"), SerializationAssert.Value<OrderId>("@OrderId(\"A-17\")"));
		Assert.Equal(new Off(), SerializationAssert.Value<Off>("@Off"));
		Assert.Equal("GBLD0308", Assert.Single(SerializationAssert.Errors<Command>("@Off(null)")).Code);
		Assert.Equal("GBLD0308", Assert.Single(SerializationAssert.Errors<Command>("@Empty({})")).Code);
		Assert.Equal("GBLD0308", Assert.Single(SerializationAssert.Errors<Command>("@OrderId")).Code);
		Assert.Equal("GBLD0308", Assert.Single(SerializationAssert.Errors<Shape>("@Circle(1)")).Code);
	}

	/// <summary>The members of a payload are checked.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-007")]
	public void PayloadMembers_ShouldBeChecked()
	{
		Assert.Equal("GBLD0505", Assert.Single(SerializationAssert.Errors<Shape>("@Circle({})")).Code);
		Assert.Equal("GBLD0506", Assert.Single(SerializationAssert.Errors<Shape>("@Circle({r: 1; q: 2})")).Code);
	}

	/// <summary>The members of a payload never select the type.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-008")]
	public void Members_ShouldNeverSelectTheType()
	{
		Assert.Equal([("GBLD0505", 1, 1), ("GBLD0506", 1, 2), ("GBLD0506", 1, 10)], SerializationAssert.Errors<Shape>("{w: 1.5; h: 2.5}"));
	}

	/// <summary>Read aliases bind and write the emitted tag; dotted tags are ordinary tags.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-009")]
	public void AliasesAndDottedTags_ShouldBind()
	{
		Shape circle = SerializationAssert.Value<Shape>("@Disc({r: 2.5})");

		Assert.Equal(new Circle(2.5), circle);
		Assert.Equal("@Circle({r:2.5})", SerializationAssert.Compact(circle));
		Assert.Equal("@acme.shapes.Circle({x:1})", SerializationAssert.Compact(SerializationAssert.Value<Named>("@acme.shapes.Circle({x: 1})")));
	}

	/// <summary>A declared concrete type accepts its own tags only.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-010")]
	public void DeclaredType_ShouldAcceptItsOwnTags()
	{
		Assert.Equal(new Circle(2.5), SerializationAssert.Value<Circle>("@Circle({r: 2.5})"));
		Assert.Equal(new Circle(2.5), SerializationAssert.Value<Circle>("@Disc({r: 2.5})"));
		Assert.Equal("GBLD0306", Assert.Single(SerializationAssert.Errors<Circle>("@Rect({w: 1.5; h: 2.5})")).Code);
	}

	/// <summary>The stable mode writes every tag.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-011")]
	public void StableMode_ShouldWriteTheTags()
	{
		Assert.Equal("first:@Circle({r:2.5});second:@Rect({w:1.5;h:2.5})", SerializationAssert.Compact(new Pair(new Circle(2.5), new Rect(1.5, 2.5))));
	}

	/// <summary>The minimal mode leaves out the tag of the default type.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-012")]
	public void MinimalMode_ShouldLeaveOutTheDefaultTag()
	{
		LodeSerializerOptions options = new() { WriterMode = WriterMode.Minimal };
		Pair value = new(new Circle(2.5), new Rect(1.5, 2.5));

		Assert.Equal("first:{r:2.5};second:@Rect({w:1.5;h:2.5})", SerializationAssert.Compact(value, options));
		Assert.Equal(value, SerializationAssert.RoundTrip(value, options));
	}

	/// <summary>A unit value keeps its tag in every slot.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-013")]
	public void UnitValue_ShouldKeepItsTag()
	{
		LodeSerializerOptions options = new() { WriterMode = WriterMode.Minimal };

		Assert.Equal("slot:@Off;own:@Off", SerializationAssert.Compact(new UnitSlots(new Off(), new Off()), options));
	}

	/// <summary>A writer fails for a type that no registry holds, without naming it.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-014")]
	public void UnregisteredType_ShouldNotBeWritten()
	{
		HandContext context = new();

		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize<Shape>(new Triangle(1), context)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.Serialize(new Dual(), context)));
	}

	/// <summary>Rejecting unknown tags still reports what else is wrong, and each tag once.</summary>
	[Fact]
	[Trait("Case", "TC-POLY-004")]
	public void RejectedUnknownTags_ShouldNotHideOtherErrors()
	{
		LodeSerializerOptions options = new() { RejectUnknownTags = true };

		Assert.Equal(
			[("GBLD0505", 1, 1), ("GBLD0305", 1, 8)],
			SerializationAssert.Errors<Drawing>("shape: @Triangle({a: 1})", options).Select(e => (e.Code, e.Line, e.Column)).OrderBy(e => e.Column));
	}

	/// <summary>A tagged newtype is written in both modes, and counts a level for its payload as the reader does.</summary>
	/// <param name="mode">The writer mode.</param>
	[Theory]
	[Trait("Case", "TC-POLY-011")]
	[InlineData(WriterMode.Stable)]
	[InlineData(WriterMode.Minimal)]
	public void Newtype_ShouldBeWrittenWithItsTag(WriterMode mode)
	{
		LodeSerializerOptions options = new() { WriterMode = mode };

		Assert.Equal("v:@OrderId(\"a\")", SerializationAssert.Compact(new Holder<Command>(new OrderId("a")), options));
		Assert.Equal("@OrderId(\"a\")", SerializationAssert.Compact<Command>(new OrderId("a"), options));
	}

	/// <summary>A tag payload is a level, so the writer refuses what the reader would refuse.</summary>
	[Fact]
	[Trait("Case", "TC-SER-011")]
	public void TagPayload_ShouldCountAsALevel()
	{
		HandContext one = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 1 } });
		HandContext two = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 2 } });
		HandContext three = new(new LodeSerializerOptions { Limits = new LodeLimits { MaxDepth = 3 } });
		Pair pair = new(new Circle(1), new Circle(2));

		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.SerializeToNode<Command>(new OrderId("a"), one)));
		Assert.IsType<InvalidOperationException>(Record.Exception(() => LodeSerializer.SerializeToNode(pair, two)));
		Assert.Null(Record.Exception(() => LodeSerializer.SerializeToNode(pair, three)));
	}
}
