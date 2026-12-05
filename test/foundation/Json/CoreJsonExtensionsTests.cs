// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Json.JmesPath;

namespace GoldBull.Json;

/// <summary>
/// Tests the guards, the failures and the results of <see cref="CoreJsonExtensions.JsonEvaluate"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreJsonExtensionsTests
{
	private const string DOCUMENT = """{"users":[{"name":"John","age":30},{"name":"Jane","age":25}]}""";

	[Fact]
	public void JsonEvaluate_WithANullDocument_Throws()
	{
		Assert.Throws<ArgumentNullException>("json", () => ((string)null!).JsonEvaluate("users"));
	}

	[Fact]
	public void JsonEvaluate_WithANullExpression_Throws()
	{
		Assert.Throws<ArgumentNullException>("expression", () => DOCUMENT.JsonEvaluate(null!));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("""{"users":""")]
	public void JsonEvaluate_WithADocumentThatIsNotJson_ThrowsForTheDocument(string json)
	{
		Assert.ThrowsAny<JsonException>(() => json.JsonEvaluate("users"));
	}

	[Theory]
	[InlineData("", JmesPathErrorType.Syntax)]
	[InlineData("   ", JmesPathErrorType.Syntax)]
	[InlineData("users[", JmesPathErrorType.Syntax)]
	[InlineData("users..name", JmesPathErrorType.Syntax)]
	[InlineData("no_such_function(users)", JmesPathErrorType.UnknownFunction)]
	[InlineData("length(users, users)", JmesPathErrorType.InvalidArity)]
	[InlineData("abs(users)", JmesPathErrorType.InvalidType)]
	public void JsonEvaluate_WithAnExpressionThatCannotBeParsedOrEvaluated_ThrowsForTheExpression(string expression, JmesPathErrorType errorType)
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => DOCUMENT.JsonEvaluate(expression));

		Assert.Equal(errorType, error.ErrorType);
	}

	[Theory]
	[InlineData("users[*].name", """["John","Jane"]""")]
	[InlineData("users[?age > `26`].name", """["John"]""")]
	[InlineData("users[0]", """{"name":"John","age":30}""")]
	[InlineData("groups", "null")]
	[InlineData("users[5].name", "null")]
	public void JsonEvaluate_ReturnsTheResultAsCompactJsonText(string expression, string expected)
	{
		Assert.Equal(expected, DOCUMENT.JsonEvaluate(expression));
	}
}
