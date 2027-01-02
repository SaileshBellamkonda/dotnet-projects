// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Json.Schema;

// The expectations follow the JSON Schema validation vocabulary (draft 2020-12, sections 6 and 10) for the keywords of the subset:
// a keyword that does not fit the type of a value leaves it alone, lengths count code points and an integer is a number without a fraction.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonSchemaTests
{
	[Theory]
	[InlineData("{}", """{"a":[1,null]}""")]
	[InlineData("""{"type":"object"}""", "{}")]
	[InlineData("""{"type":"array"}""", "[]")]
	[InlineData("""{"type":"string"}""", "\"x\"")]
	[InlineData("""{"type":"number"}""", "1.5")]
	[InlineData("""{"type":"number"}""", "2")]
	[InlineData("""{"type":"integer"}""", "2")]
	[InlineData("""{"type":"integer"}""", "2.0")]
	[InlineData("""{"type":"integer"}""", "1e300")]
	[InlineData("""{"type":"boolean"}""", "false")]
	[InlineData("""{"type":"null"}""", "null")]
	[InlineData("""{"type":["string","null"]}""", "null")]
	[InlineData("""{"properties":{"a":{"type":"string"}}}""", """{"a":"x","b":1}""")]
	[InlineData("""{"properties":{"a":{"type":"string"}}}""", "3")]
	[InlineData("""{"required":["a"]}""", """{"a":null}""")]
	[InlineData("""{"required":["a"]}""", "[]")]
	[InlineData("""{"enum":["x",2,{"a":1,"b":2}]}""", """{"b":2,"a":1}""")]
	[InlineData("""{"enum":["x",2]}""", "2.0")]
	[InlineData("""{"items":{"type":"integer"}}""", "[1,2]")]
	[InlineData("""{"additionalProperties":false,"properties":{"a":{}}}""", """{"a":1}""")]
	[InlineData("""{"additionalProperties":true}""", """{"a":1}""")]
	[InlineData("""{"additionalProperties":{"type":"integer"}}""", """{"a":1}""")]
	[InlineData("""{"minLength":2,"maxLength":2}""", "\"\\ud83d\\ude00x\"")]
	[InlineData("""{"minLength":2}""", "5")]
	[InlineData("""{"minimum":1,"maximum":3}""", "1")]
	[InlineData("""{"minimum":1,"maximum":3}""", "3")]
	[InlineData("""{"minimum":1}""", "\"0\"")]
	[InlineData("""{"title":"t","description":"d","writeOnly":true}""", "1")]
	public void TryValidate_ValueThatKeepsToTheSchema_IsAccepted(string schema, string value)
		=> Assert.True(Schema(schema).TryValidate(Element(value), out JsonSchemaViolation? violation), violation?.ToString());

	[Theory]
	[InlineData("""{"type":"object"}""", "[]", "")]
	[InlineData("""{"type":"array"}""", "{}", "")]
	[InlineData("""{"type":"string"}""", "1", "")]
	[InlineData("""{"type":"number"}""", "\"1\"", "")]
	[InlineData("""{"type":"integer"}""", "1.5", "")]
	[InlineData("""{"type":"boolean"}""", "0", "")]
	[InlineData("""{"type":"null"}""", "\"\"", "")]
	[InlineData("""{"type":["string","null"]}""", "1", "")]
	[InlineData("""{"properties":{"a":{"type":"string"}}}""", """{"a":1}""", "a")]
	[InlineData("""{"required":["a"]}""", "{}", "a")]
	[InlineData("""{"enum":["x",2]}""", "\"y\"", "")]
	[InlineData("""{"enum":[{"a":1}]}""", """{"a":2}""", "")]
	[InlineData("""{"items":{"type":"integer"}}""", """[1,"2"]""", "[1]")]
	[InlineData("""{"properties":{"f":{"properties":{"tags":{"items":{"maxLength":1}}}}}}""", """{"f":{"tags":["a","bb"]}}""", "f.tags[1]")]
	[InlineData("""{"additionalProperties":false,"properties":{"a":{}}}""", """{"a":1,"z":2}""", "z")]
	[InlineData("""{"additionalProperties":{"type":"integer"}}""", """{"a":"x"}""", "a")]
	[InlineData("""{"minLength":2}""", "\"\\ud83d\\ude00\"", "")]
	[InlineData("""{"maxLength":1}""", "\"ab\"", "")]
	[InlineData("""{"minimum":1}""", "0.5", "")]
	[InlineData("""{"maximum":3}""", "1e400", "")]
	[InlineData("""{"maximum":3}""", "3.0000000000000001", "")]
	public void TryValidate_ValueThatBreaksTheSchema_NamesWhere(string schema, string value, string path)
	{
		Assert.False(Schema(schema).TryValidate(Element(value), out JsonSchemaViolation? violation));

		Assert.Equal(path, violation.Path);
		Assert.NotEmpty(violation.Rule);
	}

	[Fact]
	public void TryValidate_Violation_DoesNotRepeatTheValue()
	{
		Assert.False(Schema("""{"properties":{"a":{"enum":["x"],"maxLength":1}}}""").TryValidate(Element("""{"a":"hunter22"}"""), out JsonSchemaViolation? violation));

		Assert.DoesNotContain("hunter22", violation.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void TryValidate_LongUnknownPropertyName_IsCutInThePath()
	{
		string name = new('n', 1000);

		Assert.False(Schema("""{"additionalProperties":false}""").TryValidate(Element($$"""{"{{name}}":1}"""), out JsonSchemaViolation? violation));

		Assert.True(violation.Path.Length <= 200);
	}

	[Theory]
	[InlineData("1", "")]
	[InlineData("""{"format":"email"}""", "format")]
	[InlineData("""{"properties":{"a":{"$ref":"#"}}}""", "properties.a.$ref")]
	[InlineData("""{"items":{"default":1}}""", "items.default")]
	[InlineData("""{"type":"text"}""", "type")]
	[InlineData("""{"type":[]}""", "type")]
	[InlineData("""{"type":[1]}""", "type")]
	[InlineData("""{"properties":[]}""", "properties")]
	[InlineData("""{"properties":{"a":true}}""", "properties.a")]
	[InlineData("""{"required":"a"}""", "required")]
	[InlineData("""{"required":[1]}""", "required")]
	[InlineData("""{"enum":[]}""", "enum")]
	[InlineData("""{"enum":1}""", "enum")]
	[InlineData("""{"items":[{}]}""", "items")]
	[InlineData("""{"additionalProperties":1}""", "additionalProperties")]
	[InlineData("""{"minLength":-1}""", "minLength")]
	[InlineData("""{"maxLength":1.5}""", "maxLength")]
	[InlineData("""{"minimum":"1"}""", "minimum")]
	[InlineData("""{"maximum":true}""", "maximum")]
	[InlineData("""{"title":1}""", "title")]
	[InlineData("""{"description":[]}""", "description")]
	[InlineData("""{"writeOnly":"true"}""", "writeOnly")]
	public void TryParse_SchemaOutsideTheSubset_IsRefusedNamingTheKeyword(string schema, string path)
	{
		Assert.False(JsonSchema.TryParse(Element(schema), out _, out JsonSchemaViolation? violation));

		Assert.Equal(path, violation.Path);
	}

	[Theory]
	[InlineData(32, true)]
	[InlineData(33, false)]
	public void TryParse_SchemaDepth_IsCappedAt32(int depth, bool accepted)
	{
		string schema = string.Concat(Enumerable.Repeat("""{"items":""", depth - 1)) + "{}" + new string('}', depth - 1);

		Assert.Equal(accepted, JsonSchema.TryParse(Element(schema, 200), out _, out _));
	}

	[Theory]
	[InlineData(64, true)]
	[InlineData(65, false)]
	public void TryValidate_ValueDepth_IsCappedAt64(int depth, bool accepted)
	{
		string value = new string('[', depth) + new string(']', depth);

		Assert.Equal(accepted, Schema("{}").TryValidate(Element(value, 200), out _));
	}

	[Fact]
	public void TryValidate_LargeArrayAndObject_AreCheckedToTheEnd()
	{
		string items = "[" + string.Join(',', Enumerable.Repeat("1", 200_000)) + ",\"x\"]";
		string members = "{" + string.Join(',', Enumerable.Range(0, 50_000).Select(index => $"\"p{index}\":1")) + "}";
		string required = "[" + string.Join(',', Enumerable.Range(0, 50_000).Select(index => $"\"p{index}\"")) + "]";

		Assert.False(Schema("""{"items":{"type":"integer"}}""").TryValidate(Element(items), out JsonSchemaViolation? violation));
		Assert.Equal("[200000]", violation.Path);
		Assert.True(Schema($$"""{"required":{{required}}}""").TryValidate(Element(members), out _));
	}

	// Every item compared with every listed value would be ten thousand million comparisons.
	[Fact]
	public void TryValidate_ManyItemsAgainstALongListOfValues_StopsAtTheWorkLimit()
	{
		string listed = "[" + string.Join(',', Enumerable.Range(0, 10_000)) + "]";
		// The last listed value, so that each item is listed and costs the whole list
		string items = "[" + string.Join(',', Enumerable.Repeat("9999", 1_000_000)) + "]";

		Assert.False(Schema($$$"""{"items":{"enum":{{{listed}}}}}""").TryValidate(Element(items), out JsonSchemaViolation? violation));

		Assert.Equal("[100]", violation.Path);
		Assert.Contains("too large", violation.Rule, StringComparison.Ordinal);
	}

	// A near miss must not be taken for the keyword, or a rule of the schema would be left unchecked
	[Theory]
	[InlineData("type")]
	[InlineData("properties")]
	[InlineData("required")]
	[InlineData("enum")]
	[InlineData("items")]
	[InlineData("additionalProperties")]
	[InlineData("minLength")]
	[InlineData("maxLength")]
	[InlineData("minimum")]
	[InlineData("maximum")]
	[InlineData("title")]
	[InlineData("description")]
	[InlineData("writeOnly")]
	public void TryParse_AKeywordThatOnlyResemblesASupportedOne_IsRefused(string keyword)
		=> Assert.All(NearMisses(keyword), near =>
		{
			Assert.False(JsonSchema.TryParse(Element($$"""{"{{near}}":1}"""), out _, out JsonSchemaViolation? violation));
			Assert.Equal(near, violation.Path);
			Assert.Contains("not supported", violation.Rule, StringComparison.Ordinal);
		});

	[Theory]
	[InlineData("object")]
	[InlineData("array")]
	[InlineData("string")]
	[InlineData("number")]
	[InlineData("integer")]
	[InlineData("boolean")]
	[InlineData("null")]
	public void TryParse_ATypeNameThatOnlyResemblesASupportedOne_IsRefused(string type)
		=> Assert.All(NearMisses(type), near =>
		{
			Assert.False(JsonSchema.TryParse(Element($$"""{"type":"{{near}}"}"""), out _, out JsonSchemaViolation? violation));
			Assert.Equal("type", violation.Path);
		});

	[Theory]
	[InlineData("""{"properties":{"\ud800":{}}}""")]
	[InlineData("""{"type":"\ud800"}""")]
	public void TryParse_ASchemaWithHalfASurrogatePair_IsRefused(string schema)
	{
		Assert.False(JsonSchema.TryParse(Element(schema), out _, out JsonSchemaViolation? violation));

		Assert.Contains("not valid", violation.Rule, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{"maxLength":1}""", "\"\\ud800\"")]
	[InlineData("{}", """{"\ud800":1}""")]
	public void TryValidate_AValueWithHalfASurrogatePair_IsRefused(string schema, string value)
	{
		Assert.False(Schema(schema).TryValidate(Element(value), out JsonSchemaViolation? violation));

		Assert.Contains("not valid", violation.Rule, StringComparison.Ordinal);
	}

	// The word with the case of one letter changed, once for each letter
	private static IEnumerable<string> NearMisses(string word)
	{
		ArgumentNullException.ThrowIfNull(word);

		return Enumerable.Range(0, word.Length).Select(index =>
		{
			char[] near = word.ToCharArray();
			near[index] = char.IsUpper(near[index]) ? char.ToLowerInvariant(near[index]) : char.ToUpperInvariant(near[index]);
			return new string(near);
		});
	}

	private static JsonElement Element(string json, int maxDepth = 64) => JsonElement.Parse(json, new JsonDocumentOptions { MaxDepth = maxDepth });

	private static JsonSchema Schema(string json)
	{
		Assert.True(JsonSchema.TryParse(Element(json, 200), out JsonSchema? schema, out JsonSchemaViolation? violation), violation?.ToString());
		return schema;
	}
}
