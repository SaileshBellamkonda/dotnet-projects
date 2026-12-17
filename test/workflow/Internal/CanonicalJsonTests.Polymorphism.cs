// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Internal;

public sealed partial class CanonicalJsonTests
{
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
}
