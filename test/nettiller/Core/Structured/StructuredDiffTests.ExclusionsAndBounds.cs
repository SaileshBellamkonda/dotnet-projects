// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

public sealed partial class StructuredDiffTests
{
	#region Exclusions

	/// <summary>
	/// Verifies that an excluded key is ignored at any depth on both sides and that key names compare ordinal.
	/// </summary>
	[Fact]
	public void Compare_WithExcludeKeys_IgnoresThoseMembersAtAnyDepth()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["uptime", "counters"] };

		// Act
		StructuredDiffResult ignored = Compare(
			"{\"uptime\":1,\"a\":{\"counters\":[1],\"x\":1},\"l\":[{\"uptime\":5,\"x\":1}]}",
			"{\"uptime\":2,\"a\":{\"x\":1},\"l\":[{\"x\":1,\"uptime\":9}]}",
			options);
		StructuredDiffResult caseSensitive = Compare("{\"Uptime\":1}", "{\"Uptime\":2}", options);

		// Assert
		Assert.True(ignored.AreEqual);
		Assert.Equal(1, caseSensitive.ChangedCount);
	}

	/// <summary>
	/// Verifies the glob grammar of ExcludePaths: a whole token <c>*</c> is exactly one token, <c>**</c> is zero or more tokens, anything else is literal.
	/// </summary>
	[Theory]
	[InlineData("/a/b", true)]
	[InlineData("/a/*", true)]
	[InlineData("/*/b", true)]
	[InlineData("/*/*", true)]
	[InlineData("/a/**", true)]
	[InlineData("/**/b", true)]
	[InlineData("/**", true)]
	[InlineData("/a/**/b", true)]
	[InlineData("/a", true)]
	[InlineData("/*", true)]
	[InlineData("/a/b/c", false)]
	[InlineData("/a/c", false)]
	[InlineData("/b", false)]
	[InlineData("/a*/b", false)]
	[InlineData("/l/*/x", false)]
	public void Compare_WithExcludePaths_FollowsTheGlobGrammar(string glob, bool excludesTheMember)
	{
		// Arrange: the member /a/b differs; the member /a/other is equal so the document is not trivially empty.
		StructuredDiffOptions options = new() { ExcludePaths = [glob] };

		// Act
		StructuredDiffResult result = Compare("{\"a\":{\"b\":1,\"other\":1}}", "{\"a\":{\"b\":2,\"other\":1}}", options);

		// Assert
		Assert.Equal(excludesTheMember, result.AreEqual);
	}

	/// <summary>
	/// Verifies that <c>**</c> matches zero tokens (so <c>/a/**</c> excludes <c>a</c> itself) and many, and that the wildcard reaches through list elements.
	/// </summary>
	[Fact]
	public void Compare_WithDoubleStarGlob_MatchesZeroOrMoreTokens()
	{
		// Arrange
		StructuredDiffOptions deep = new() { ExcludePaths = ["/**/volatile"] };
		StructuredDiffOptions self = new() { ExcludePaths = ["/a/**"] };

		// Act
		StructuredDiffResult deepResult = Compare(
			"{\"volatile\":1,\"x\":{\"y\":[{\"volatile\":1},{\"k\":1}]}}",
			"{\"volatile\":2,\"x\":{\"y\":[{\"volatile\":2},{\"k\":1}]}}",
			deep);
		StructuredDiffResult selfResult = Compare("{\"a\":{\"deep\":[1]},\"b\":1}", "{\"a\":7,\"b\":1}", self);

		// Assert
		Assert.True(deepResult.AreEqual);
		Assert.True(selfResult.AreEqual);
	}

	/// <summary>
	/// Verifies that a glob token is unescaped as in RFC 6901 (<c>~1</c> is a slash, <c>~0</c> a tilde) and that a member literally named <c>*</c> cannot be addressed.
	/// </summary>
	[Fact]
	public void Compare_WithEscapedGlobTokens_MatchesLiteralNames()
	{
		// Arrange
		StructuredDiffOptions slash = new() { ExcludePaths = ["/a~1b"] };
		StructuredDiffOptions tilde = new() { ExcludePaths = ["/~0"] };
		StructuredDiffOptions star = new() { ExcludePaths = ["/*"] };

		// Act
		StructuredDiffResult slashResult = Compare("{\"a/b\":1}", "{\"a/b\":2}", slash);
		StructuredDiffResult tildeResult = Compare("{\"~\":1}", "{\"~\":2}", tilde);
		StructuredDiffResult starResult = Compare("{\"*\":1,\"keep\":1}", "{\"*\":1,\"keep\":2}", star);

		// Assert
		Assert.True(slashResult.AreEqual);
		Assert.True(tildeResult.AreEqual);
		Assert.True(starResult.AreEqual);
	}

	/// <summary>
	/// Verifies that exclusions apply to object members only: a glob that matches a list element or the root has no effect.
	/// </summary>
	[Fact]
	public void Compare_WithAGlobThatMatchesAListElementOrTheRoot_HasNoEffect()
	{
		// Arrange
		StructuredDiffOptions element = new() { ExcludePaths = ["/l/0"] };
		StructuredDiffOptions root = new() { ExcludePaths = [string.Empty] };

		// Act
		StructuredDiffResult elementResult = Compare("{\"l\":[1,2]}", "{\"l\":[5,2]}", element);
		StructuredDiffResult rootResult = Compare("{\"a\":1}", "{\"a\":2}", root);

		// Assert
		Assert.Equal(1, elementResult.ChangedCount);
		Assert.Equal(1, rootResult.ChangedCount);
	}

	/// <summary>
	/// Verifies that excluded members are also absent from the values of a change, so a volatile or secret member never reaches the result.
	/// </summary>
	[Fact]
	public void Compare_WithExclusions_PrunesTheValuesOfTheResult()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["secret"], ExcludePaths = ["/**/clock"] };

		// Act
		StructuredDiffResult result = Compare(
			"{\"v\":{\"secret\":\"s1\",\"clock\":1,\"keep\":1}}",
			"{\"v\":[{\"secret\":\"s2\",\"clock\":2}]}",
			options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal("{\"keep\":1}", change.OldValue!.ToJsonString());
		Assert.Equal("[{}]", change.NewValue!.ToJsonString());
	}

	#endregion

	#region Bounds

	/// <summary>
	/// Verifies that the result stops at <see cref="StructuredDiffOptions.MaxChanges"/>: it is flagged truncated, holds exactly that many changes and is not equal.
	/// </summary>
	[Fact]
	public void Compare_WithMoreChangesThanMaxChanges_ReturnsATruncatedResult()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxChanges = 3 };

		// Act
		StructuredDiffResult result = Compare("[1,2,3,4,5,6]", "[0,0,0,0,0,0]", options);

		// Assert
		Assert.True(result.IsTruncated);
		Assert.False(result.AreEqual);
		Assert.Equal(3, result.Changes.Count);
		Assert.Equal(3, result.ChangedCount);
	}

	/// <summary>
	/// Verifies that exactly <see cref="StructuredDiffOptions.MaxChanges"/> changes are not truncated.
	/// </summary>
	[Fact]
	public void Compare_WithExactlyMaxChanges_IsNotTruncated()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxChanges = 3 };

		// Act
		StructuredDiffResult result = Compare("[1,2,3]", "[0,0,0]", options);

		// Assert
		Assert.False(result.IsTruncated);
		Assert.Equal(3, result.Changes.Count);
	}

	/// <summary>
	/// Verifies that a container nested at <see cref="StructuredDiffOptions.MaxDepth"/> is compared as one unit: a difference deep inside is one change at the node, an equal subtree is no change.
	/// </summary>
	[Fact]
	public void Compare_WithSubtreesBeyondMaxDepth_ComparesThemAsOneUnit()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxDepth = 2 };

		// Act
		StructuredDiffResult changed = Compare("{\"a\":{\"b\":{\"c\":1,\"d\":2}}}", "{\"a\":{\"b\":{\"c\":1,\"d\":3}}}", options);
		StructuredDiffResult equal = Compare("{\"a\":{\"b\":{\"c\":1,\"d\":[1,2]}}}", "{\"a\":{\"b\":{\"d\":[1,2],\"c\":1.0}}}", options);

		// Assert
		StructuredChange change = Assert.Single(changed.Changes);
		Assert.Equal("/a/b", change.OldPath);
		Assert.Equal("{\"c\":1,\"d\":2}", change.OldValue!.ToJsonString());
		Assert.True(equal.AreEqual);
	}

	#endregion

	#region Options

	/// <summary>
	/// Verifies that an option out of range or malformed is refused with an <see cref="ArgumentException"/> naming the parameter.
	/// </summary>
	[Fact]
	public void Compare_WithInvalidOptions_ThrowsArgumentException()
	{
		// Arrange
		StructuredDiffOptions[] invalid =
		[
			new() { MaxDepth = 0 },
			new() { MaxChanges = 0 },
			new() { MaxChanges = -1 },
			new() { ListMode = (StructuredListMode)7 },
			new() { ExcludeKeys = ["ok", null!] },
			new() { ExcludePaths = ["no-leading-slash"] },
			new() { ExcludePaths = ["/bad~2escape"] },
			new() { ExcludePaths = ["/ends~"] },
			new() { ExcludePaths = [null!] },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["bad glob"] = ["/id"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = [] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = null! } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["id"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/a~9"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = [null!] } },
		];

		foreach (StructuredDiffOptions options in invalid)
		{
			// Act
			ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => StructuredDiff.Compare(Parse("{}"), Parse("{}"), options));

			// Assert
			Assert.Equal("options", exception.ParamName);
		}
	}

	/// <summary>
	/// Verifies the defaults of the options.
	/// </summary>
	[Fact]
	public void Options_WithoutValues_HaveTheDocumentedDefaults()
	{
		// Arrange & Act
		StructuredDiffOptions options = new();

		// Assert
		Assert.Equal(64, StructuredDiffOptions.DEFAULT_MAX_DEPTH);
		Assert.Equal(10_000, StructuredDiffOptions.DEFAULT_MAX_CHANGES);
		Assert.Equal(StructuredDiffOptions.DEFAULT_MAX_DEPTH, options.MaxDepth);
		Assert.Equal(StructuredDiffOptions.DEFAULT_MAX_CHANGES, options.MaxChanges);
		Assert.Equal(StructuredListMode.Positional, options.ListMode);
		Assert.Null(options.ExcludeKeys);
		Assert.Null(options.ExcludePaths);
		Assert.Null(options.KeyPaths);
	}

	#endregion
}
