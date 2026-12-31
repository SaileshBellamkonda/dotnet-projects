// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Tests of the binding of flags, collections, dictionary keys and further types through a generated context.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "The test runner supplies the arguments of a theory.")]
public sealed class CollectionBindingTests
{
	/// <summary>Flags names are combined.</summary>
	[Theory]
	[Trait("Case", "TC-SER-024")]
	[InlineData("Access", "v: []", "ok v:[\"None\"] 0")]
	[InlineData("Access", "v: [\"Read\", \"Delete\"]", "ok v:[\"Read\",\"Delete\"] 5")]
	[InlineData("Access", "v: [\"ReadWrite\", \"Read\"]", "ok v:[\"ReadWrite\"] 3")]
	[InlineData("Access?", "v: null", "ok v:null")]
	[InlineData("List<Access>", "v: [[\"Read\"], []]", "ok v:[[\"Read\"],[\"None\"]]")]
	[InlineData("Dictionary<string, Access>", "v: {x: [\"Write\"]}", "ok v:{x:[\"Write\"]}")]
	public void Flags_ShouldCombineTheirNames(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>Anything but a list of member names is GBLD0308.</summary>
	[Theory]
	[Trait("Case", "TC-SER-025")]
	[InlineData("Access", "v: [\"Execute\"]", "error GBLD0308@5")]
	[InlineData("Access", "v: [\"read\"]", "error GBLD0308@5")]
	[InlineData("Access", "v: [1]", "error GBLD0308@5")]
	[InlineData("Access", "v: [\"Read\", null]", "error GBLD0308@13")]
	[InlineData("Access", "v: \"Read\"", "error GBLD0308@4")]
	[InlineData("Access", "v: 1", "error GBLD0308@4")]
	public void OtherValue_ShouldNotBeFlags(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A declared value is one name, any other its single-bit names.</summary>
	[Theory]
	[Trait("Case", "TC-SER-026")]
	[InlineData("flags", "v:[\"None\"]|v:[\"Read\",\"Delete\"]|v:[\"ReadWrite\"]|v:[\"Read\",\"Write\",\"Delete\"]|v:[]")]
	public void Flags_ShouldBeWrittenAsNames(string value, string expected)
		=> Assert.Equal(expected, BindingProbe.Write(value));

	/// <summary>Bits without a name are not written.</summary>
	[Theory]
	[Trait("Case", "TC-SER-027")]
	[InlineData("bits8", "throws The flags value has a bit that no member covers.")]
	[InlineData("bits9", "throws The flags value has a bit that no member covers.")]
	public void BitsWithoutAName_ShouldNotBeWritten(string value, string expected)
		=> Assert.Equal(expected, BindingProbe.Write(value));

	/// <summary>A collection is a List, holds the elements and reads back.</summary>
	[Theory]
	[Trait("Case", "TC-SER-028")]
	[InlineData("SortedSet<int>", "1,2,3")]
	[InlineData("FrozenSet<int>", "1,2,3")]
	[InlineData("ReadOnlyCollection<int>", "3,1,2")]
	[InlineData("ReadOnlySet<int>", "1,2,3")]
	[InlineData("ObservableCollection<int>", "3,1,2")]
	[InlineData("ReadOnlyObservableCollection<int>", "3,1,2")]
	[InlineData("LinkedList<int>", "3,1,2")]
	public void Collections_ShouldBeLists(string type, string expected)
		=> AssertElements(type, "v: [3, 1, 2]", expected, ordered: type is not ("FrozenSet<int>" or "ReadOnlySet<int>"));

	/// <summary>Queues and stacks keep their order, and a stack reads back the same.</summary>
	[Theory]
	[Trait("Case", "TC-SER-029")]
	[InlineData("Queue<int>", "v: [3, 2, 1]", "ok v:[3,2,1] 3")]
	[InlineData("Stack<int>", "v: [3, 2, 1]", "ok v:[3,2,1] 3")]
	[InlineData("ImmutableQueue<int>", "v: [3, 2, 1]", "ok v:[3,2,1] 3")]
	[InlineData("ImmutableStack<int>", "v: [3, 2, 1]", "ok v:[3,2,1] 3")]
	public void QueuesAndStacks_ShouldKeepTheirOrder(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>Immutable collections hold the elements, or none.</summary>
	[Theory]
	[Trait("Case", "TC-SER-030")]
	[InlineData("ImmutableArray<int>")]
	[InlineData("ImmutableList<int>")]
	[InlineData("ImmutableHashSet<int>")]
	[InlineData("ImmutableSortedSet<int>")]
	[InlineData("ImmutableQueue<int>")]
	[InlineData("ImmutableStack<int>")]
	[InlineData("IImmutableList<int>")]
	[InlineData("IImmutableSet<int>")]
	[InlineData("IImmutableQueue<int>")]
	[InlineData("IImmutableStack<int>")]
	public void ImmutableCollections_ShouldRoundTrip(string type)
		=> AssertImmutable(type);

	/// <summary>A set rejects a second equal element, by ordinal equality for strings.</summary>
	[Theory]
	[Trait("Case", "TC-SER-031")]
	[InlineData("SortedSet<string>")]
	[InlineData("FrozenSet<string>")]
	[InlineData("ReadOnlySet<string>")]
	[InlineData("ImmutableHashSet<string>")]
	[InlineData("ImmutableSortedSet<string>")]
	[InlineData("IImmutableSet<string>")]
	public void Sets_ShouldRejectDuplicates(string type)
		=> AssertDistinct(type);

	/// <summary>A map type holds both entries and reads back; the sorted ones write in order.</summary>
	[Theory]
	[Trait("Case", "TC-SER-032")]
	[InlineData("SortedDictionary<string, int>")]
	[InlineData("SortedList<string, int>")]
	[InlineData("ConcurrentDictionary<string, int>")]
	[InlineData("ReadOnlyDictionary<string, int>")]
	[InlineData("FrozenDictionary<string, int>")]
	[InlineData("ImmutableDictionary<string, int>")]
	[InlineData("ImmutableSortedDictionary<string, int>")]
	[InlineData("IImmutableDictionary<string, int>")]
	public void MapTypes_ShouldRoundTrip(string type)
		=> AssertMap(type);

	/// <summary>Sorted strings are in ordinal order.</summary>
	[Theory]
	[Trait("Case", "TC-SER-033")]
	[InlineData("SortedSet<string>", "v: [\"b\", \"a\", \"B\"]", "ok v:[\"B\",\"a\",\"b\"]")]
	[InlineData("ImmutableSortedSet<string>", "v: [\"b\", \"a\", \"B\"]", "ok v:[\"B\",\"a\",\"b\"]")]
	[InlineData("SortedDictionary<string, int>", "v: {b: 1; a: 2; B: 3}", "ok v:{B:3;a:2;b:1}")]
	[InlineData("SortedList<string, int>", "v: {b: 1; a: 2; B: 3}", "ok v:{B:3;a:2;b:1}")]
	[InlineData("ImmutableSortedDictionary<string, int>", "v: {b: 1; a: 2; B: 3}", "ok v:{B:3;a:2;b:1}")]
	public void SortedStrings_ShouldBeOrdinal(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>Keys of other types bind and write the same text.</summary>
	[Theory]
	[Trait("Case", "TC-SER-034")]
	[InlineData("Color", "Red")]
	[InlineData("int", "0")]
	[InlineData("sbyte", "-128")]
	[InlineData("byte", "255")]
	[InlineData("short", "-32768")]
	[InlineData("ushort", "65535")]
	[InlineData("uint", "4294967295")]
	[InlineData("long", "-9223372036854775808")]
	[InlineData("ulong", "18446744073709551615")]
	[InlineData("Int128", "-170141183460469231731687303715884105728")]
	[InlineData("UInt128", "340282366920938463463374607431768211455")]
	[InlineData("System.Numerics.BigInteger", "123456789012345678901234567890")]
	[InlineData("char", "a")]
	[InlineData("Guid", "6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11")]
	public void Keys_ShouldRoundTrip(string key, string text)
		=> Assert.Equal($"ok v:{{{Written(text)}:1}}", BindingProbe.Read($"Dictionary<{key}, int>", $"v: {{\"{text}\": 1}}"));

	/// <summary>A key that is not the written form is GBLD0308 at the key.</summary>
	[Theory]
	[Trait("Case", "TC-SER-035")]
	[InlineData("int", "01")]
	[InlineData("int", "+1")]
	[InlineData("int", "1_000")]
	[InlineData("int", " 1")]
	[InlineData("int", "-0")]
	[InlineData("int", "0x1")]
	[InlineData("int", "1.0")]
	[InlineData("byte", "256")]
	[InlineData("char", "ab")]
	[InlineData("char", "")]
	[InlineData("Guid", "6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11")]
	[InlineData("Guid", "{6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11}")]
	[InlineData("Color", "red")]
	[InlineData("Color", "0")]
	[InlineData("Color", "Crimson")]
	public void KeyInAnotherForm_ShouldBeRejected(string key, string text)
		=> Assert.Equal("error GBLD0308@5", BindingProbe.Read($"Dictionary<{key}, int>", $"v: {{\"{text}\": 1}}"));

	/// <summary>A key without a name or a text is not written.</summary>
	[Theory]
	[Trait("Case", "TC-SER-036")]
	[InlineData("enum-key", "throws The enum value has no declared name.")]
	[InlineData("char-key", "throws GBLD0310")]
	public void KeyWithoutText_ShouldNotBeWritten(string value, string expected)
		=> Assert.Equal(expected, BindingProbe.Write(value));

	/// <summary>Byte memory is Bytes, never a List.</summary>
	[Theory]
	[Trait("Case", "TC-SER-037")]
	[InlineData("Memory<byte>", "v: b\"AQID\"", "ok v:b\"AQID\"")]
	[InlineData("Memory<byte>", "v: b\"\"", "ok v:b\"\"")]
	[InlineData("Memory<byte>", "v: [1, 2]", "error GBLD0308@4")]
	[InlineData("ReadOnlyMemory<byte>", "v: b\"AQID\"", "ok v:b\"AQID\"")]
	[InlineData("ReadOnlyMemory<byte>", "v: b\"\"", "ok v:b\"\"")]
	[InlineData("ReadOnlyMemory<byte>", "v: [1, 2]", "error GBLD0308@4")]
	[InlineData("ImmutableArray<byte>", "v: b\"AQID\"", "ok v:b\"AQID\"")]
	[InlineData("ImmutableArray<byte>", "v: b\"\"", "ok v:b\"\"")]
	[InlineData("ImmutableArray<byte>", "v: [1, 2]", "error GBLD0308@4")]
	public void ByteMemory_ShouldBeBytes(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>An array that was never initialized is not written as empty.</summary>
	[Theory]
	[Trait("Case", "TC-SER-037")]
	[InlineData("default-array", "throws The ImmutableArray is not initialized.")]
	public void DefaultImmutableArray_ShouldNotBeWritten(string value, string expected)
		=> Assert.Equal(expected, BindingProbe.Write(value));

	/// <summary>A tuple is a List of its items.</summary>
	[Theory]
	[Trait("Case", "TC-SER-038")]
	[InlineData("ValueTuple<int>", "v: [1]", "ok v:[1]")]
	[InlineData("Tuple<int>", "v: [1]", "ok v:[1]")]
	[InlineData("(int, string)", "v: [1,\"a\"]", "ok v:[1,\"a\"]")]
	[InlineData("Tuple<int, string>", "v: [1,\"a\"]", "ok v:[1,\"a\"]")]
	[InlineData("(int, int, int, int, int, int, int, int, int)", "v: [1,2,3,4,5,6,7,8,9]", "ok v:[1,2,3,4,5,6,7,8,9]")]
	[InlineData("Tuple<int, int, int, int, int, int, int, Tuple<int, int>>", "v: [1,2,3,4,5,6,7,8,9]", "ok v:[1,2,3,4,5,6,7,8,9]")]
	[InlineData("(int A, (int B, int C) D)", "v: [1,[2,3]]", "ok v:[1,[2,3]]")]
	public void Tuples_ShouldBeLists(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A list of another length or a wrong item is GBLD0308.</summary>
	[Theory]
	[Trait("Case", "TC-SER-039")]
	[InlineData("(int, string)", "v: []", "error GBLD0308@4")]
	[InlineData("(int, string)", "v: [1]", "error GBLD0308@4")]
	[InlineData("(int, string)", "v: [1, \"a\", 2]", "error GBLD0308@4")]
	[InlineData("(int, string)", "v: [\"a\", \"a\"]", "error GBLD0308@5")]
	[InlineData("(int, string)", "v: {item1: 1; item2: \"a\"}", "error GBLD0308@4")]
	[InlineData("Tuple<int, string>", "v: []", "error GBLD0308@4")]
	[InlineData("Tuple<int, string>", "v: [1]", "error GBLD0308@4")]
	[InlineData("Tuple<int, string>", "v: [1, \"a\", 2]", "error GBLD0308@4")]
	[InlineData("Tuple<int, string>", "v: [\"a\", \"a\"]", "error GBLD0308@5")]
	[InlineData("Tuple<int, string>", "v: {item1: 1; item2: \"a\"}", "error GBLD0308@4")]
	public void TupleThatDoesNotFit_ShouldBeRejected(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A pair is a map of key and value.</summary>
	[Theory]
	[Trait("Case", "TC-SER-040")]
	[InlineData("KeyValuePair<string, int>", "v: {key: \"a\"; value: 1}", "ok v:{key:\"a\";value:1}")]
	[InlineData("KeyValuePair<string, int>", "v: {key: \"a\"}", "error GBLD0505@4")]
	[InlineData("KeyValuePair<string, int>", "v: {key: \"a\"; value: 1; x: 2}", "error GBLD0506@25")]
	[InlineData("KeyValuePair<string, int>", "v: [\"a\", 1]", "error GBLD0308@4")]
	public void Pairs_ShouldBeMaps(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>Versions, endpoints and networks are Strings.</summary>
	[Theory]
	[Trait("Case", "TC-SER-041")]
	[InlineData("Version", "v: \"1.2\"", "ok v:\"1.2\"")]
	[InlineData("Version", "v: \"1.2.3.4\"", "ok v:\"1.2.3.4\"")]
	[InlineData("IPEndPoint", "v: \"1.2.3.4:80\"", "ok v:\"1.2.3.4:80\"")]
	[InlineData("IPEndPoint", "v: \"[::1]:80\"", "ok v:\"[::1]:80\"")]
	[InlineData("IPNetwork", "v: \"10.0.0.0/8\"", "ok v:\"10.0.0.0/8\"")]
	[InlineData("IPNetwork", "v: \"2001:db8::/32\"", "ok v:\"2001:db8::/32\"")]
	public void StringTypes_ShouldRoundTrip(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A malformed text is GBLD0308.</summary>
	[Theory]
	[Trait("Case", "TC-SER-042")]
	[InlineData("Version", "v: \"1\"", "error GBLD0308@4")]
	[InlineData("Version", "v: \"1.2.3.4.5\"", "error GBLD0308@4")]
	[InlineData("Version", "v: \"1.-2\"", "error GBLD0308@4")]
	[InlineData("Version", "v: \"a\"", "error GBLD0308@4")]
	[InlineData("Version", "v: 1", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: \"1.2.3.4\"", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: \"::1\"", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: \"[::1]\"", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: \"1.2.3.4:65536\"", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: \"host:80\"", "error GBLD0308@4")]
	[InlineData("IPEndPoint", "v: 1", "error GBLD0308@4")]
	[InlineData("IPNetwork", "v: \"10.0.0.0\"", "error GBLD0308@4")]
	[InlineData("IPNetwork", "v: \"10.0.0.0/33\"", "error GBLD0308@4")]
	[InlineData("IPNetwork", "v: \"x/8\"", "error GBLD0308@4")]
	[InlineData("IPNetwork", "v: 1", "error GBLD0308@4")]
	public void MalformedStringType_ShouldBeRejected(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A Regex is its pattern, or a map with its options.</summary>
	[Theory]
	[Trait("Case", "TC-SER-043")]
	[InlineData("Regex", "v: \"^a+$\"", "ok v:\"^a+$\" None 1000")]
	[InlineData("Regex", "v: {pattern: \"a\"; options: [\"IgnoreCase\", \"Multiline\"]}", "ok v:{pattern:\"a\";options:[\"IgnoreCase\",\"Multiline\"]} IgnoreCase, Multiline 1000")]
	[InlineData("Regex", "v: {pattern: \"a\"; options: []}", "ok v:\"a\" None 1000")]
	public void Regex_ShouldKeepPatternAndOptions(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A pattern over a limit or an invalid one builds no Regex.</summary>
	[Theory]
	[Trait("Case", "TC-SER-044")]
	[InlineData("Regex", "v: \"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"", "error GBLD0022@4")]
	[InlineData("Regex", "v: \"a{1001}\"", "error GBLD0026@4")]
	[InlineData("Regex", "v: \"(\"", "error GBLD0412@4")]
	[InlineData("Regex", "v: {pattern: \"a\"; options: [\"Nope\"]}", "error GBLD0308@29")]
	[InlineData("Regex", "v: {options: []}", "error GBLD0505@4")]
	[InlineData("Regex", "v: 1", "error GBLD0308@4")]
	[InlineData("Regex", "v: {pattern: \"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}", "error GBLD0022@14")]
	[InlineData("Regex", "v: {pattern: \"a{1001}\"}", "error GBLD0026@14")]
	[InlineData("Regex", "v: {pattern: \"(\"}", "error GBLD0412@14")]
	[InlineData("Regex", "v: \"(?:a{40}){40}\"", "error GBLD0026@4")]
	[InlineData("Regex", "v: \"(?x)(a{40}) {40}\"", "error GBLD0026@4")]
	[InlineData("Regex", "v: \"[{]{1001}\"", "error GBLD0026@4")]
	public void Regex_ShouldBeRejected(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>Escapes, classes, group marks and comments count as the pattern language says.</summary>
	/// <param name="pattern">A pattern of exactly the largest size.</param>
	[Theory]
	[Trait("Case", "TC-SER-044")]
	[InlineData("a{1000}")]
	[InlineData("[a-z]{1000}")]
	[InlineData("\\p{L}{1000}")]
	[InlineData("(?<n>a){1000}")]
	[InlineData("(?i:ab){500}")]
	[InlineData("(?#x{5000})a")]
	[InlineData("[]{]{1000}")]
	[InlineData("[a-z-[b]]{1000}")]
	public void PatternOfTheLargestSize_ShouldBind(string pattern)
		=> Assert.StartsWith("ok ", BindingProbe.Read("Regex", $"v: {{pattern: {Quoted(pattern)}; options: []}}"), StringComparison.Ordinal);

	/// <summary>A repetition inside a group of any kind counts.</summary>
	/// <param name="pattern">A pattern over the largest size.</param>
	[Theory]
	[Trait("Case", "TC-SER-044")]
	[InlineData("(?<name>a{40}){40}")]
	[InlineData("(?i:a{40}){40}")]
	[InlineData("(?=a{40}){40}")]
	[InlineData("\\p{L}{1001}")]
	[InlineData("[a-z-[b]]{1001}")]
	[InlineData("a{1,1001}")]
	[InlineData("a{99999999999999999999}")]
	public void PatternOverTheLargestSize_ShouldBeRejected(string pattern)
		=> Assert.Equal("error GBLD0026@4", BindingProbe.Read("Regex", $"v: {Quoted(pattern)}"));

	/// <summary>Ignored white space, comments and classes are read as the engine reads them.</summary>
	/// <param name="pattern">A pattern that repeats a million times.</param>
	[Theory]
	[Trait("Case", "TC-SER-044")]
	[InlineData("( {1000}){1000}(?x)")]
	[InlineData("(?x)#[\n(?-x)( {1000}){1000}]")]
	[InlineData("(?x)(\u00a0{1000}){1000}")]
	[InlineData("[[:a:]]{1000}")]
	[InlineData("[-[]( {1000}){1000}]")]
	[InlineData("[a\\-[]( {1000}){1000}]")]
	[InlineData("(?x:a)( {1000}){1000}")]
	[InlineData("((?x)a)( {1000}){1000}")]
	public void HiddenRepetition_ShouldBeRejected(string pattern)
		=> Assert.Equal("error GBLD0026@14", BindingProbe.Read("Regex", $"v: {{pattern: {Escaped(pattern)}}}"));

	/// <summary>What the engine ignores does not count.</summary>
	/// <param name="pattern">A pattern of at most the largest size.</param>
	[Theory]
	[Trait("Case", "TC-SER-044")]
	[InlineData("(?x)(a {1000})")]
	[InlineData("(?x) a {1000} # ( {1000}){1000}")]
	[InlineData("(?x)[a #]{1000}")]
	[InlineData("[a-z-[b]]{1000}")]
	[InlineData("(?x)[[:a:]#]( {1000}){1000}")]
	public void IgnoredText_ShouldNotCount(string pattern)
		=> Assert.StartsWith("ok ", BindingProbe.Read("Regex", $"v: {Escaped(pattern)}"), StringComparison.Ordinal);

	/// <summary>A member on the sign bit is a single bit like any other.</summary>
	[Theory]
	[Trait("Case", "TC-SER-026")]
	[InlineData("Signed", "A", -2147483647L)]
	[InlineData("Tiny", "Low", -127L)]
	[InlineData("Wide", "Low", -9223372036854775807L)]
	public void FlagsOnTheSignBit_ShouldRoundTrip(string type, string low, long value)
	{
		string read = BindingProbe.Read(type, $"v: [\"High\", \"{low}\"]");

		Assert.StartsWith($"ok v:[\"{low}\",\"High\"]", read, StringComparison.Ordinal);
		Assert.EndsWith(" " + value.ToString(CultureInfo.InvariantCulture), read, StringComparison.Ordinal);
	}

	/// <summary>A zone identifier has no written form that reads back.</summary>
	[Theory]
	[Trait("Case", "TC-SER-042")]
	[InlineData("scoped-address")]
	[InlineData("scoped-endpoint")]
	[InlineData("scoped-network")]
	public void ScopedAddress_ShouldNotBeWritten(string value)
		=> Assert.Equal("throws An address with a zone identifier cannot be written.", BindingProbe.Write(value));

	/// <summary>Keys and elements that share a hash code under the default comparer are bound in linear time.</summary>
	[Theory]
	[Trait("Case", "TC-SER-032")]
	[InlineData("HashSet<long>")]
	[InlineData("FrozenSet<long>")]
	[InlineData("ImmutableHashSet<long>")]
	[InlineData("Dictionary<long, int>")]
	public void CraftedKeys_ShouldNotCollide(string type)
	{
		// Both halves of each number are equal, so the hash code of every one of them is zero.
		IEnumerable<string> keys = Enumerable.Range(1, 50_000).Select(i => (((long)i << 32) | (uint)i).ToString(CultureInfo.InvariantCulture));
		string document = type.StartsWith("Dictionary", StringComparison.Ordinal)
			? $"v: {{{string.Join("; ", keys.Select(k => $"\"{k}\": 1"))}}}"
			: $"v: [{string.Join(", ", keys)}]";
		_ = BindingProbe.Read(type, type.StartsWith("Dictionary", StringComparison.Ordinal) ? "v: {}" : "v: []");
		Stopwatch time = Stopwatch.StartNew();

		string read = BindingProbe.Read(type, document);

		Assert.StartsWith("ok ", read, StringComparison.Ordinal);
		Assert.InRange(time.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(2));
	}

	/// <summary>Tuples stand as dictionary values, and flags as array elements.</summary>
	[Theory]
	[Trait("Case", "TC-SER-038")]
	[InlineData("Dictionary<string, (int, string)>", "v: {a: [1, \"b\"]}", "ok v:{a:[1,\"b\"]}")]
	[InlineData("Access[]", "v: [[\"Read\", \"Delete\"], []]", "ok v:[[\"Read\",\"Delete\"],[\"None\"]]")]
	public void NestedForms_ShouldRoundTrip(string type, string text, string expected)
		=> Assert.Equal(expected, BindingProbe.Read(type, text));

	/// <summary>A document holds no more distinct patterns than the limit; equal ones count once.</summary>
	[Fact]
	[Trait("Case", "TC-SER-044")]
	public void MorePatternsThanTheLimit_ShouldBeRejected()
	{
		string Document(int count, Func<int, int> pattern)
			=> $"v: [{string.Join(", ", Enumerable.Range(0, count).Select(i => $"\"a{pattern(i)}\""))}]";

		Assert.StartsWith("ok ", BindingProbe.Read("List<Regex>", Document(100, i => i % 64)), StringComparison.Ordinal);
		Assert.StartsWith("error GBLD0027@", BindingProbe.Read("List<Regex>", Document(65, i => i)), StringComparison.Ordinal);
	}

	/// <summary>A document cannot ask for a compiled Regex; a program's own one is written with the name.</summary>
	[Fact]
	[Trait("Case", "TC-SER-043")]
	public void CompiledOption_ShouldBeReadButNotApplied()
	{
		Assert.Equal("ok v:\"a\" None 1000", BindingProbe.Read("Regex", "v: {pattern: \"a\"; options: [\"Compiled\"]}"));
		Assert.Equal(
			"ok v:{pattern:\"a\";options:[\"IgnoreCase\"]} IgnoreCase 1000",
			BindingProbe.Read("Regex", "v: {pattern: \"a\"; options: [\"IgnoreCase\", \"Compiled\"]}"));
		Assert.Equal("v:{pattern:\"a\";options:[\"Compiled\"]}", BindingProbe.Write("compiled-regex"));
	}

	/// <summary>A Regex has the match timeout of the options, one second by default.</summary>
	[Fact]
	[Trait("Case", "TC-SER-045")]
	public void Regex_ShouldHaveAMatchTimeout()
	{
		Assert.Equal("ok v:\"a\" None 1000", BindingProbe.Read("Regex", "v: \"a\""));
		Assert.Equal("ok v:\"a\" None 250", BindingProbe.Read("Regex", "v: \"a\"", 250));
		Assert.Equal("ok v:\"a\" None 250", BindingProbe.Read("Regex", "v: {pattern: \"a\"}", 250));
		Assert.Throws<ArgumentOutOfRangeException>(() => new LodeSerializerOptions { RegexMatchTimeout = TimeSpan.Zero });
		Assert.Throws<ArgumentOutOfRangeException>(() => new LodeSerializerOptions { RegexMatchTimeout = System.Threading.Timeout.InfiniteTimeSpan });
	}

	private static string Quoted(string text)
		=> $"\"{text.Replace("\\", "\\\\", StringComparison.Ordinal)}\"";

	private static string Escaped(string text)
		=> Quoted(text).Replace("\n", "\\n", StringComparison.Ordinal);

	private static string Written(string key)
		=> key.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') && !char.IsAsciiDigit(key[0]) && key[0] != '-' ? key : $"\"{key}\"";

	private static void AssertElements(string type, string text, string expected, bool ordered)
	{
		string read = BindingProbe.Read(type, text);

		Assert.StartsWith("ok v:[", read, StringComparison.Ordinal);
		string[] items = read["ok v:[".Length..read.IndexOf(']', StringComparison.Ordinal)].Split(',');
		Assert.Equal(expected.Split(','), ordered ? items : [.. items.Order(StringComparer.Ordinal)]);
		// What follows the list says which element a queue or stack gives first, and is no part of the document.
		Assert.Equal(read, BindingProbe.Read(type, read["ok ".Length..(read.IndexOf(']', StringComparison.Ordinal) + 1)]));
	}

	private static void AssertImmutable(string type)
	{
		AssertElements(type, "v: [2, 1]", type is "ImmutableSortedSet<int>" || type.Contains("Set", StringComparison.Ordinal) ? "1,2" : "2,1", ordered: type == "ImmutableSortedSet<int>" || !type.Contains("Set", StringComparison.Ordinal));
		Assert.Equal("ok v:[]", BindingProbe.Read(type, "v: []"));
	}

	private static void AssertDistinct(string type)
	{
		Assert.Equal("error GBLD0308@10", BindingProbe.Read(type, "v: [\"a\", \"a\"]"));
		string both = BindingProbe.Read(type, "v: [\"a\", \"A\"]");
		Assert.StartsWith("ok v:[", both, StringComparison.Ordinal);
		Assert.Contains("\"a\"", both, StringComparison.Ordinal);
		Assert.Contains("\"A\"", both, StringComparison.Ordinal);
	}

	private static void AssertMap(string type)
	{
		string read = BindingProbe.Read(type, "v: {b: 2; a: 1}");

		Assert.Contains(read, (string[])["ok v:{a:1;b:2}", "ok v:{b:2;a:1}"]);
		if (type.StartsWith("Sorted", StringComparison.Ordinal) || type.StartsWith("ImmutableSorted", StringComparison.Ordinal))
		{
			Assert.Equal("ok v:{a:1;b:2}", read);
		}

		Assert.Equal(read, BindingProbe.Read(type, read["ok ".Length..]));
	}
}
