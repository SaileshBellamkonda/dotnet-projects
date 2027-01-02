// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Connections;

using static GoldBull.Workflow.Steps.Rest.Definitions;

namespace GoldBull.Workflow.Steps.Rest;

// The expectations come from the definition format of the package read-me and guide: a closed set of members, strict JSON and a cap on size and depth.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConnectorDefinitionLoadTests
{
	[Fact]
	public void Load_ValidDocument_ReadsEveryMember()
	{
		RestConnectorDefinition definition = Load(ValidText());

		Assert.Equal((1, "crm", 2, "Invented CRM", "http"), (definition.Format, definition.Name, definition.Version, definition.Title, definition.ConnectionType));
		Assert.Equal("Reads and creates customers of an invented service.", definition.Description);
		RestOperationDefinition list = definition.Operations["list-customers"];
		Assert.Equal(("List customers", "Lists the customers of a region."), (list.Label, list.Description));
		Assert.Equal(("GET", "v1/regions/{region}/customers"), (list.Method, list.Path));
		Assert.Equal("{name}", list.Query!["name"]);
		Assert.Equal("{trace}", list.Headers!["X-Trace"]);
		Assert.Equal(JsonValueKind.Object, list.Input!.Value.ValueKind);
		Assert.Equal("body", list.Output!.Select);
		Assert.Equal("array", list.Output.Schema!.Value.GetProperty("type").GetString());
		Assert.Equal(PagingStyle.Cursor, list.Paging!.Style);
		Assert.Equal(("data", "meta.next", "pageToken", 100, 10, 1000), (list.Paging.Items, list.Paging.Next, list.Paging.Parameter, list.Paging.PageSize, list.Paging.MaxPages, list.Paging.MaxItems));
		Assert.Equal(RestErrorOutcome.Empty, list.Errors!["404"].Outcome);
		Assert.Equal((RestErrorOutcome.Retry, "error.message"), (list.Errors["500-599"].Outcome, list.Errors["500-599"].Message));
		Assert.False(list.Idempotent);
		RestOperationDefinition create = definition.Operations["create-customer"];
		Assert.Equal("{ name: name, age: age }", create.Body);
		Assert.True(create.Idempotent);
		Assert.Equal("Idempotency-Key", create.IdempotencyHeader);
	}

	[Fact]
	public void Load_ByteOrderMark_IsSkipped() => Assert.Equal("crm", Load("\uFEFF" + ValidText()).Name);

	[Fact]
	public void Load_NullStream_Throws() => Assert.Throws<ArgumentNullException>(() => RestConnectorDefinition.Load(null!));

	[Theory]
	[InlineData("")]
	[InlineData("[]")]
	[InlineData("null")]
	[InlineData("{ \"format\": 1,")]
	public void Load_NotADefinition_IsRefused(string text) => Refused(text);

	[Fact]
	public void Load_CommentOrTrailingComma_IsRefused()
	{
		Refused("/* c */" + ValidText());
		Refused(ValidText().Replace("\"format\": 1,", "\"format\": 1,,", StringComparison.Ordinal));
	}

	[Fact]
	public void Load_UnknownMemberOfTheHeader_IsRefused() => Refused(d => d["owner"] = "x", null, "owner");

	[Fact]
	public void Load_UnknownMemberOfAnOperation_IsRefused() => Refused(d => d.Operation("create-customer")["timeout"] = 1, "create-customer", "timeout");

	[Fact]
	public void Load_UnknownMemberOfPaging_IsRefused() => Refused(d => d.Operation("list-customers")["paging"]!["size"] = 1, "list-customers", "paging.size");

	[Fact]
	public void Load_MemberInAnotherCase_IsRefused() => Refused(d => d["Title"] = "x", null, "Title");

	[Theory]
	[InlineData("\"format\": 1,", "\"format\": 1, \"format\": 1,")]
	[InlineData("\"method\": \"POST\",", "\"method\": \"POST\", \"method\": \"POST\",")]
	[InlineData("\"404\": { \"outcome\": \"empty\" },", "\"404\": { \"outcome\": \"empty\" }, \"404\": { \"outcome\": \"fail\" },")]
	[InlineData("\"minimum\": 0,", "\"minimum\": 0, \"minimum\": 1,")]
	[InlineData("\"expand\": \"owner\"", "\"expand\": \"owner\", \"expand\": \"owner\"")]
	public void Load_DuplicateMember_IsRefused(string member, string twice)
	{
		string text = ValidText();
		Assert.Contains(member, text, StringComparison.Ordinal);

		Refused(text.Replace(member, twice, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("headers", "x-trace")]
	public void Load_HeaderTwiceInAnotherCase_IsRefused(string member, string name)
		=> Refused(d => d.Operation("list-customers")[member]![name] = "a", "list-customers", $"{member}.{name}");

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public void Load_UnknownFormat_IsRefused(int format) => Refused(d => d["format"] = format, null, "format");

	[Fact]
	public void Load_MissingRequiredMember_NamesIt()
	{
		RestConnectorDefinitionException refusal = Refused(d => d.Operation("create-customer").Remove("method"), "create-customer", "method");

		Assert.Contains("method", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_NullForAMember_IsRefused()
	{
		Refused(d => d["operations"] = null, null, "operations");
		Refused(d => d["operations"]!["create-customer"] = null, "create-customer", "operations");
		Refused(d => d.Operation("list-customers")["query"]!["name"] = null, "list-customers", "query.name");
		Refused(d => d.Operation("list-customers")["errors"]!["404"] = null, "list-customers", "errors.404");
	}

	[Fact]
	public void Load_NoOperation_IsRefused() => Refused(d => d["operations"] = new JsonObject(), null, "operations");

	[Theory]
	[InlineData("tcp")]
	[InlineData("HTTP")]
	public void Load_OtherConnectionType_IsRefused(string type) => Refused(d => d["connectionType"] = type, null, "connectionType");

	[Fact]
	public void Load_VersionBelowOne_IsRefused() => Refused(d => d["version"] = 0, null, "version");

	[Theory]
	[InlineData(64, true)]
	[InlineData(65, false)]
	public void Load_ConnectorName_IsCappedAt64(int length, bool loads)
	{
		JsonObject document = Valid();
		document["name"] = new string('a', length);

		AssertLoads(document, loads);
	}

	[Theory]
	[InlineData(128, true)]
	[InlineData(129, false)]
	public void Load_OperationName_IsCappedAt128(int length, bool loads)
	{
		JsonObject document = Valid();
		JsonObject operations = document["operations"]!.AsObject();
		JsonNode operation = operations["create-customer"]!.DeepClone();
		operations[new string('a', length)] = operation;

		AssertLoads(document, loads);
	}

	[Theory]
	[InlineData("")]
	[InlineData("a b")]
	[InlineData("a/b")]
	[InlineData("a.b")]
	[InlineData("caf\u00e9")]
	public void Load_NameWithOtherCharacters_IsRefused(string name)
	{
		Refused(d => d["name"] = name, null, "name");

		JsonObject document = Valid();
		document["operations"]![name] = document.Operation("create-customer").DeepClone();
		Refused(document.ToJsonString());
	}

	// The steps would be Rest/RestPublished/..., and a step name that holds /RestPublished/ is one of a published connector.
	[Theory]
	[InlineData("RestPublished")]
	[InlineData("restpublished")]
	public void Load_ReservedConnectorName_IsRefused(string name) => Refused(d => d["name"] = name, null, "name");

	[Theory]
	[InlineData("title", 100)]
	[InlineData("description", 1000)]
	public void Load_ConnectorText_IsCapped(string member, int limit)
	{
		JsonObject document = Valid();
		document[member] = new string('a', limit);
		Load(document);

		Refused(d => d[member] = new string('a', limit + 1), null, member);
	}

	[Theory]
	[InlineData("label", 100)]
	[InlineData("description", 1000)]
	public void Load_OperationText_IsCapped(string member, int limit)
	{
		JsonObject document = Valid();
		document.Operation("list-customers")[member] = new string('a', limit);
		Load(document);

		Refused(d => d.Operation("list-customers")[member] = new string('a', limit + 1), "list-customers", member);
	}

	[Fact]
	public void Load_DocumentOfOneMebibyte_IsReadAndOneByteMoreIsRefused()
	{
		string text = ValidText();
		int padding = (1024 * 1024) - System.Text.Encoding.UTF8.GetByteCount(text);

		Load(text + new string(' ', padding));
		Assert.Contains("1 MiB", Refused(text + new string(' ', padding + 1)).Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_DeeplyNestedDocument_IsRefused()
	{
		string nested = new string('[', 200) + new string(']', 200);

		Refused(ValidText().Replace("\"enum\": [\"eu\", \"us\"]", "\"enum\": " + nested, StringComparison.Ordinal));
	}

	// Text that is only decoded when somebody reads it must not get past the loader.
	[Fact]
	public void Load_HalfASurrogatePairInASchema_IsRefused()
		=> Refused(ValidText().Replace("\"eu\", \"us\"", "\"\\ud800\"", StringComparison.Ordinal));

	[Fact]
	public void Load_InvalidUtf8InASchema_IsRefused()
	{
		byte[] document = System.Text.Encoding.UTF8.GetBytes(ValidText());
		document[ValidText().IndexOf("\"eu\"", StringComparison.Ordinal) + 1] = 0xFF;
		using MemoryStream stream = new(document);

		Assert.Throws<RestConnectorDefinitionException>(() => RestConnectorDefinition.Load(stream));
	}

	// Many places at which a secret pattern could start: the search has to stay linear and end in the loader's own answer.
	[Theory]
	[InlineData("-eyJaaaaa")]
	[InlineData("-sk-aaaaa")]
	public void Load_LongTextThatNearlyLooksLikeASecret_IsAnswered(string part)
	{
		JsonObject document = Valid();
		document.Operation("list-customers")["headers"]!["X-A"] = string.Concat(Enumerable.Repeat(part, 90_000));

		try
		{
			Load(document);
		}
		catch (RestConnectorDefinitionException refusal)
		{
			Assert.Equal("headers.X-A", refusal.Member);
		}
	}

	[Fact]
	public void Equals_SerializedAndLoadedAgain_IsEqual()
	{
		RestConnectorDefinition definition = Load(ValidText());

		using MemoryStream stream = new(definition.ToUtf8Bytes());
		RestConnectorDefinition again = RestConnectorDefinition.Load(stream);

		Assert.Equal(definition, again);
		Assert.Equal(definition.GetHashCode(), again.GetHashCode());
	}

	[Fact]
	public void Equals_AnotherMemberValue_IsNotEqual()
	{
		JsonObject document = Valid();
		document.Operation("create-customer")["input"]!["properties"]!["age"]!["maximum"] = 149;

		Assert.NotEqual(Load(ValidText()), Load(document));
		Assert.False(Load(ValidText()).Equals(null));
	}

	private static void AssertLoads(JsonObject document, bool loads)
	{
		if (loads)
		{
			Load(document);
		}
		else
		{
			Refused(document.ToJsonString());
		}
	}
}
