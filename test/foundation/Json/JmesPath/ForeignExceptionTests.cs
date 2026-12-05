// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests that only a <see cref="JmesPathException"/> leaves an evaluation: a result a custom function cannot give as JSON, and a
/// document with a string that is no string.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForeignExceptionTests
{
	private sealed class Marker;

	private sealed class ThrowingConverter(Func<Exception> failure) : JsonConverter<Marker>
	{
		public override Marker Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> throw new NotSupportedException();

		public override void Write(Utf8JsonWriter writer, Marker value, JsonSerializerOptions options)
			=> throw failure();
	}

	private static JsonValue Failing(Func<Exception> failure)
	{
		JsonTypeInfo<Marker> info = JsonMetadataServices.CreateValueInfo<Marker>(new JsonSerializerOptions { TypeInfoResolver = JsonTypeInfoResolver.Combine() }, new ThrowingConverter(failure));
		return JsonValue.Create(new Marker(), info)!;
	}

	private static JmesPathException Run(Func<Exception> failure)
	{
		JsonValue node = Failing(failure);
		JmesPathEngine engine = new([new EngineTests.TestFunction("fail", _ => node)]);

		return Assert.Throws<JmesPathException>(() => engine.Parse("fail()").EvaluateJson("{}"));
	}

	/// <summary>A result that cannot be written is a refusal of the engine, not the exception of the serializer.</summary>
	[Theory]
	[InlineData(typeof(JsonException))]
	[InlineData(typeof(NotSupportedException))]
	[InlineData(typeof(InvalidOperationException))]
	public void Evaluate_OfAResultThatCannotBeWritten_ShouldFailWithInvalidValue(Type failure)
	{
		JmesPathException thrown = Run(() => (Exception)Activator.CreateInstance(failure, "no way")!);

		Assert.Equal(JmesPathErrorType.InvalidValue, thrown.ErrorType);
		Assert.IsType(failure, thrown.InnerException);
	}

	/// <summary>A result nested deeper than the limit is still a limit that was exceeded.</summary>
	[Fact]
	public void Evaluate_OfAResultNestedTooDeeply_ShouldFailWithLimitExceeded()
	{
		JsonArray root = [];
		for (int level = 1; level < 200; level++)
		{
			root = new JsonArray(root);
		}

		JmesPathEngine engine = new([new EngineTests.TestFunction("deep", _ => root)]);

		JmesPathException thrown = Assert.Throws<JmesPathException>(() => engine.Parse("deep()").EvaluateJson("{}"));

		Assert.Equal(JmesPathErrorType.LimitExceeded, thrown.ErrorType);
	}

	/// <summary>
	/// An expression that holds a surrogate without its pair, in any kind of text, is a syntax error. The surrogate is a marker that the
	/// test replaces, because the test framework would replace it in the data itself.
	/// </summary>
	[Theory]
	[InlineData("'<H>'")]
	[InlineData("'a<L>b'")]
	[InlineData("\"<H>\"")]
	[InlineData("`\"<H>\"`")]
	[InlineData("a || '<H>x'")]
	[InlineData("<L>")]
	public void Parse_OfAnExpressionWithALoneSurrogate_ShouldFailWithSyntax(string expression)
	{
		ArgumentNullException.ThrowIfNull(expression);
		string text = expression.Replace("<H>", "\uD800", StringComparison.Ordinal).Replace("<L>", "\uDC00", StringComparison.Ordinal);

		JmesPathException thrown = Assert.Throws<JmesPathException>(() => JmesPathExpression.Parse(text));

		Assert.Equal(JmesPathErrorType.Syntax, thrown.ErrorType);
	}

	/// <summary>A surrogate pair in an expression is one character.</summary>
	[Fact]
	public void Evaluate_OfAnExpressionWithASurrogatePair_ShouldGiveTheCharacter()
		=> Assert.Equal("\U0001F600", JsonNode.Parse(JmesPathExpression.Parse("'\U0001F600'").EvaluateJson("{}"))?.GetValue<string>());

	/// <summary>A string with an unpaired surrogate is refused or used, and never leaves as a foreign exception.</summary>
	[Theory]
	[InlineData("!s")]
	[InlineData("s || 'x'")]
	[InlineData("s && 'x'")]
	[InlineData("[?s]")]
	[InlineData("a[?s]")]
	[InlineData("not_null(s, 'x')")]
	[InlineData("s == 'x'")]
	public void Evaluate_OfAStringWithALoneSurrogate_ShouldEndWithAResultOrARefusal(string expression)
	{
		const string document = """{"s":"\uD800","a":[{"s":"\uDC00"}]}""";

		try
		{
			_ = JmesPathExpression.Parse(expression).EvaluateJson(document);
		}
		catch (JmesPathException)
		{
			// A refusal is as good as a result here.
		}
	}
}
