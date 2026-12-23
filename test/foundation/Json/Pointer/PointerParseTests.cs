// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Pointer;

/// <summary>
/// Tests the string form, the URI fragment form and the value behaviour of a JSON Pointer.
/// </summary>
/// <remarks>
/// <para>
/// The syntax cases follow RFC 6901: section 3 (syntax), section 4 (unescaping order), section 5 (string examples) and
/// section 6 (URI fragment examples). The rules on length and unpaired surrogates are decisions of this repository.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PointerParseTests
{
	// RFC 6901 section 5, unless a row says otherwise.
	[Theory]
	[InlineData("", new string[0])]
	[InlineData("/foo", new[] { "foo" })]
	[InlineData("/foo/0", new[] { "foo", "0" })]
	[InlineData("/", new[] { "" })]
	[InlineData("/a~1b", new[] { "a/b" })]
	[InlineData("/c%d", new[] { "c%d" })]
	[InlineData("/e^f", new[] { "e^f" })]
	[InlineData("/g|h", new[] { "g|h" })]
	[InlineData("/i\\j", new[] { "i\\j" })]
	[InlineData("/k\"l", new[] { "k\"l" })]
	[InlineData("/ ", new[] { " " })]
	[InlineData("/m~0n", new[] { "m~n" })]
	[InlineData("//", new[] { "", "" })] // Section 3: a reference token may be empty.
	[InlineData("/~01", new[] { "~1" })] // Section 4: ~1 is decoded before ~0.
	[InlineData("/\U0001F600", new[] { "\U0001F600" })] // Section 3: any Unicode character; here a surrogate pair.
	public void Parse_WithPointerText_ShouldGiveSegmentsAndRoundTrip(string text, string[] segments)
	{
		ArgumentNullException.ThrowIfNull(segments);

		JsonPointer pointer = JsonPointer.Parse(text);

		Assert.Equal(segments, pointer.Segments);
		Assert.Equal(text, pointer.ToString());
		Assert.Equal(segments.Length == 0, pointer.IsRoot);
	}

	// Section 3: a pointer starts with "/" unless it is empty, and "~" is followed by "0" or "1".
	[Theory]
	[InlineData("foo", 0)]
	[InlineData("#/foo", 0)]
	[InlineData("/a~", 2)]
	[InlineData("/a~2", 2)]
	[InlineData("/a~/b", 2)]
	public void Parse_WithBadSyntax_ShouldThrowAtThePosition(string text, int position)
	{
		JsonPointerException exception = Assert.Throws<JsonPointerException>(() => JsonPointer.Parse(text));

		Assert.Equal(position, exception.Position);
	}

	// Repository decision: a malformed text is a false return, never an exception.
	[Theory]
	[InlineData("foo")]
	[InlineData("/a~")]
	[InlineData("/a~2")]
	public void TryParse_WithBadSyntax_ShouldReturnFalseWithTheError(string text)
	{
		bool parsed = JsonPointer.TryParse(text, out JsonPointer? result, out JsonPointerException? error);

		Assert.False(parsed);
		Assert.Null(result);
		Assert.NotNull(error);
	}

	[Fact]
	public void TryParse_WithPointerText_ShouldReturnThePointer()
	{
		bool parsed = JsonPointer.TryParse("/foo/0", out JsonPointer? result, out JsonPointerException? error);

		Assert.True(parsed);
		Assert.Null(error);
		Assert.Equal("/foo/0", result?.ToString());
	}

	// Repository decision: the limit is 8,192 characters of the escaped text.
	[Fact]
	public void Parse_WithTextOfMaxLength_ShouldSucceed()
	{
		string text = "/" + new string('a', JsonPointer.MaxLength - 1);

		Assert.Equal(8_192, JsonPointer.MaxLength);
		Assert.Equal(text, JsonPointer.Parse(text).ToString());
	}

	[Fact]
	public void Parse_WithTextLongerThanMaxLength_ShouldBeRefused()
	{
		string text = "/" + new string('a', JsonPointer.MaxLength);

		Assert.Throws<JsonPointerException>(() => JsonPointer.Parse(text));
		Assert.False(JsonPointer.TryParse(text, out _, out _));
	}

	// Repository decision: an unpaired surrogate has no UTF-8 form, so section 6 could not round trip it. The strings are
	// built here because an attribute argument cannot hold them.
	[Fact]
	public void Parse_WithUnpairedSurrogate_ShouldBeRefused()
	{
		char high = '\uD83D';
		char low = '\uDE00';

		foreach (string text in new[] { $"/a{high}", $"/a{low}", $"/a{low}{high}", $"/{high}/{low}" })
		{
			Assert.Throws<JsonPointerException>(() => JsonPointer.Parse(text));
			Assert.False(JsonPointer.TryParse(text, out _, out _));
		}
	}

	[Fact]
	public void CreateAndAppend_WithUnpairedSurrogate_ShouldThrow()
	{
		string segment = new('\uD83D', 1);

		Assert.Null(Assert.Throws<JsonPointerException>(() => JsonPointer.Create(["ok", "a" + segment])).Position);
		Assert.Null(Assert.Throws<JsonPointerException>(() => JsonPointer.Root.Append("a" + segment)).Position);
	}

	// The limit counts the escaped text, so "~" and "/" cost two characters.
	[Fact]
	public void Create_WithTextBeyondMaxLength_ShouldThrow()
	{
		Assert.Null(Assert.Throws<JsonPointerException>(() => JsonPointer.Create([new string('a', JsonPointer.MaxLength)])).Position);
		Assert.Throws<JsonPointerException>(() => JsonPointer.Create([new string('~', JsonPointer.MaxLength / 2)]));
		Assert.Throws<JsonPointerException>(() => JsonPointer.Create(Enumerable.Repeat(string.Empty, JsonPointer.MaxLength + 1)));
	}

	[Fact]
	public void Append_UpToAndBeyondMaxLength_ShouldStopAtTheLimit()
	{
		JsonPointer pointer = JsonPointer.Parse("/" + new string('a', JsonPointer.MaxLength - 3));

		Assert.Equal(JsonPointer.MaxLength, pointer.Append("b").ToString().Length);
		Assert.Null(Assert.Throws<JsonPointerException>(() => pointer.Append("bb")).Position);
		Assert.Throws<JsonPointerException>(() => pointer.Append("/"));
		Assert.Throws<JsonPointerException>(() => pointer.Append(10));
	}

	[Fact]
	public void Create_WithSegments_ShouldEscapeThemAndCopyTheList()
	{
		List<string> segments = ["a/b", "m~n", "", "0"];

		JsonPointer pointer = JsonPointer.Create(segments);
		segments[0] = "changed";

		Assert.Equal("/a~1b/m~0n//0", pointer.ToString());
		Assert.Equal(["a/b", "m~n", "", "0"], pointer.Segments);
		Assert.Equal(JsonPointer.Root, JsonPointer.Create([]));
	}

	[Fact]
	public void Append_WithNameAndIndex_ShouldGiveANewPointer()
	{
		JsonPointer pointer = JsonPointer.Root.Append("a/b");

		JsonPointer appended = pointer.Append(12);

		Assert.Equal("/a~1b", pointer.ToString());
		Assert.Equal("/a~1b/12", appended.ToString());
		Assert.Equal(["a/b", "12"], appended.Segments);
	}

	// Repository decision: invalid arguments are argument exceptions, not pointer exceptions.
	[Fact]
	public void Members_WithInvalidArguments_ShouldThrowArgumentExceptions()
	{
		Assert.Throws<ArgumentNullException>(() => JsonPointer.Parse(null!));
		Assert.Throws<ArgumentNullException>(() => JsonPointer.TryParse(null!, out _, out _));
		Assert.Throws<ArgumentNullException>(() => JsonPointer.ParseUriFragment(null!));
		Assert.Throws<ArgumentNullException>(() => JsonPointer.Create(null!));
		Assert.Throws<ArgumentException>(() => JsonPointer.Create([null!]));
		Assert.Throws<ArgumentNullException>(() => JsonPointer.Root.Append(null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => JsonPointer.Root.Append(-1));
	}

	[Fact]
	public void Root_ShouldHaveNoSegmentsAndNoParent()
	{
		Assert.True(JsonPointer.Root.IsRoot);
		Assert.Empty(JsonPointer.Root.Segments);
		Assert.Null(JsonPointer.Root.Parent);
		Assert.Equal(string.Empty, JsonPointer.Root.ToString());
		Assert.Equal(JsonPointer.Root, JsonPointer.Parse(string.Empty));
	}

	[Fact]
	public void Parent_ShouldDropOneSegmentAtATime()
	{
		JsonPointer pointer = JsonPointer.Parse("/a/b");

		Assert.Equal("/a", pointer.Parent?.ToString());
		Assert.Equal(JsonPointer.Root, pointer.Parent?.Parent);
	}

	[Fact]
	public void Segments_ShouldNotExposeAMutableList()
	{
		IReadOnlyList<string> segments = JsonPointer.Parse("/a/b").Segments;

		Assert.IsNotType<string[]>(segments);
		Assert.IsNotType<List<string>>(segments);
		Assert.True(segments is not IList<string> list || list.IsReadOnly);
	}

	// Equality is by the reference tokens, compared ordinally.
	[Fact]
	public void Equality_WithSameSegments_ShouldBeEqual()
	{
		JsonPointer parsed = JsonPointer.Parse("/a~1b/0");
		JsonPointer created = JsonPointer.Create(["a/b", "0"]);

		Assert.True(parsed.Equals(created));
		Assert.True(parsed.Equals((object)created));
		Assert.True(parsed == created);
		Assert.False(parsed != created);
		Assert.Equal(parsed.GetHashCode(), created.GetHashCode());
	}

	[Theory]
	[InlineData("/a", "/A")]
	[InlineData("", "/")]
	[InlineData("/a", "/a/")]
	[InlineData("/a/b", "/a~1b")]
	[InlineData("/\u00E9", "/e\u0301")] // Section 4: no Unicode normalization is applied.
	public void Equality_WithDifferentSegments_ShouldNotBeEqual(string first, string second)
	{
		JsonPointer left = JsonPointer.Parse(first);
		JsonPointer right = JsonPointer.Parse(second);

		Assert.False(left.Equals(right));
		Assert.False(left == right);
		Assert.True(left != right);
	}

	[Fact]
	[SuppressMessage("Maintainability", "CA1508:Avoid dead conditional code", Justification = "The comparison of two null pointers is what the operator under test has to answer.")]
	public void Equality_WithNull_ShouldOnlyMatchNull()
	{
		JsonPointer pointer = JsonPointer.Root;
		JsonPointer? none = null;

		Assert.False(pointer.Equals(none));
		Assert.False(pointer == none);
		Assert.True(pointer != none);
		Assert.True(none == null);
	}

	// Section 6 examples, then RFC 3986 section 3.5 (what a fragment may hold) and section 6's UTF-8 rule.
	[Theory]
	[InlineData("", "#")]
	[InlineData("/foo", "#/foo")]
	[InlineData("/foo/0", "#/foo/0")]
	[InlineData("/", "#/")]
	[InlineData("/a~1b", "#/a~1b")]
	[InlineData("/c%d", "#/c%25d")]
	[InlineData("/e^f", "#/e%5Ef")]
	[InlineData("/g|h", "#/g%7Ch")]
	[InlineData("/i\\j", "#/i%5Cj")]
	[InlineData("/k\"l", "#/k%22l")]
	[InlineData("/ ", "#/%20")]
	[InlineData("/m~0n", "#/m~0n")]
	[InlineData("/!$&'()*+,;=:@?-._", "#/!$&'()*+,;=:@?-._")]
	[InlineData("/#", "#/%23")]
	[InlineData("/\u00E9", "#/%C3%A9")]
	[InlineData("/\U0001F600", "#/%F0%9F%98%80")]
	public void UriFragment_ShouldConvertBothWays(string text, string fragment)
	{
		Assert.Equal(fragment, JsonPointer.Parse(text).ToUriFragment());
		Assert.Equal(text, JsonPointer.ParseUriFragment(fragment).ToString());
	}

	// RFC 3986 section 2.1: the hexadecimal digits of a percent-encoding are not case sensitive.
	[Fact]
	public void ParseUriFragment_WithLowerCaseHexDigits_ShouldDecode()
		=> Assert.Equal("/e^f", JsonPointer.ParseUriFragment("#/e%5ef").ToString());

	// A missing "#", a broken percent-encoding, bytes that are not UTF-8, and decoded text that is not a pointer.
	[Theory]
	[InlineData("")]
	[InlineData("/foo")]
	[InlineData("#foo")]
	[InlineData("#/%")]
	[InlineData("#/%2")]
	[InlineData("#/%zz")]
	[InlineData("#/%C3")]
	[InlineData("#/%ED%A0%80")] // The UTF-8 style encoding of a surrogate, which is not UTF-8.
	[InlineData("#/a~2")]
	public void ParseUriFragment_WithBadFragment_ShouldThrow(string fragment)
		=> Assert.Throws<JsonPointerException>(() => JsonPointer.ParseUriFragment(fragment));

	// The limit applies to the pointer the fragment encodes, not to the longer encoded text.
	[Fact]
	public void ParseUriFragment_ShouldLimitTheDecodedLength()
	{
		string spaces = string.Concat(Enumerable.Repeat("%20", JsonPointer.MaxLength - 1));

		Assert.Equal(JsonPointer.MaxLength, JsonPointer.ParseUriFragment("#/" + spaces).ToString().Length);
		Assert.Throws<JsonPointerException>(() => JsonPointer.ParseUriFragment("#/" + spaces + "%20"));
	}
}
