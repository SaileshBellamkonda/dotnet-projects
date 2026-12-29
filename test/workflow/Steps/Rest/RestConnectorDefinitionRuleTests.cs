// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using static GoldBull.Workflow.Steps.Rest.Definitions;

namespace GoldBull.Workflow.Steps.Rest;

// Each test stands for one entry of the list of documents the format refuses: methods, paths, expressions, headers, secrets, retries, paging and schemas.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConnectorDefinitionRuleTests
{
	private const string LIST = "list-customers";
	private const string CREATE = "create-customer";

	[Theory]
	[InlineData("GET")]
	[InlineData("HEAD")]
	[InlineData("POST")]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("DELETE")]
	[InlineData("OPTIONS")]
	public void Load_ListedMethod_IsAccepted(string method)
	{
		JsonObject document = Valid();
		document.Operation(CREATE)["method"] = method;

		Load(document);
	}

	[Theory]
	[InlineData("get")]
	[InlineData("TRACE")]
	[InlineData("CONNECT")]
	[InlineData("")]
	public void Load_OtherMethod_IsRefused(string method) => Refused(d => d.Operation(CREATE)["method"] = method, CREATE, "method");

	[Theory]
	[InlineData("/v1/customers")]
	[InlineData("//evil.example/v1")]
	[InlineData("\\\\evil.example")]
	[InlineData("https://evil.example/v1")]
	[InlineData("v1/../admin")]
	[InlineData("./v1")]
	[InlineData("v1/..")]
	[InlineData("v1/%2e%2e/admin")]
	[InlineData("v1/%2E./admin")]
	[InlineData("v1/%252e%252e/admin")]
	[InlineData("v1/%2e/admin")]
	[InlineData("v1/a%2F..%2Fb")]
	[InlineData("v1/customers?limit=1")]
	[InlineData("v1/customers#top")]
	[InlineData("v1/a\\b")]
	[InlineData("v1/a\nb")]
	[InlineData("v1/{region")]
	[InlineData("v1/}")]
	[InlineData("v1/{}")]
	[InlineData("")]
	public void Load_UnsafePath_IsRefused(string path) => Refused(d => d.Operation(CREATE)["path"] = path, CREATE, "path");

	[Fact]
	public void Load_PathLongerThanTheCap_IsRefused() => Refused(d => d.Operation(CREATE)["path"] = new string('a', 2049), CREATE, "path");

	[Theory]
	[InlineData("body", CREATE, "body")]
	[InlineData("output.select", LIST, "output.select")]
	[InlineData("paging.items", LIST, "paging.items")]
	[InlineData("paging.next", LIST, "paging.next")]
	[InlineData("errors.500-599.message", LIST, "errors.500-599.message")]
	public void Load_InvalidExpression_IsRefused(string at, string operation, string member)
		=> Refused(d => Set(d.Operation(operation), at, "a ||"), operation, member);

	[Fact]
	public void Load_ExpressionLongerThanTheCap_IsRefused() => Refused(d => d.Operation(CREATE)["body"] = new string('a', 8193), CREATE, "body");

	[Theory]
	[InlineData("Authorization")]
	[InlineData("authorization")]
	[InlineData("Proxy-Authorization")]
	[InlineData("Cookie")]
	[InlineData("HOST")]
	[InlineData("Forwarded")]
	[InlineData("X-Forwarded-For")]
	[InlineData("x-forwarded-host")]
	[InlineData("X-Forwarded-Anything")]
	[InlineData("X-HTTP-Method-Override")]
	[InlineData("X-HTTP-Method")]
	[InlineData("x-method-override")]
	[InlineData("X-Original-URL")]
	[InlineData("X-Rewrite-URL")]
	[InlineData("Content-Length")]
	[InlineData("content-length")]
	[InlineData("Transfer-Encoding")]
	[InlineData("Connection")]
	[InlineData("Keep-Alive")]
	[InlineData("TE")]
	[InlineData("Trailer")]
	[InlineData("Upgrade")]
	[InlineData("Expect")]
	[InlineData("Proxy-Connection")]
	public void Load_ReservedHeader_IsRefused(string header)
	{
		Refused(d => d.Operation(LIST)["headers"]![header] = "a", LIST, $"headers.{header}");

		// The exemption of the idempotency header covers names that look like a credential only.
		Refused(d => d.Operation(CREATE)["idempotencyHeader"] = header, CREATE, "idempotencyHeader");
	}

	[Theory]
	[InlineData("X-Authorization-Id")]
	[InlineData("X-Token")]
	[InlineData("Client-SECRET")]
	[InlineData("X-Password")]
	[InlineData("X-Credential")]
	[InlineData("X-Api-Key")]
	[InlineData("ApiKey")]
	[InlineData("X_Api_Key")]
	[InlineData("X-Access-Key")]
	[InlineData("X-Private-Key")]
	[InlineData("Ocp-Apim-Subscription-Key")]
	[InlineData("X-Session-Id")]
	[InlineData("X-Signature")]
	public void Load_CredentialLikeHeader_IsRefused(string header) => Refused(d => d.Operation(LIST)["headers"]![header] = "a", LIST, $"headers.{header}");

	[Fact]
	public void Load_CredentialLikeIdempotencyHeader_IsAccepted()
	{
		JsonObject document = Valid();
		document.Operation(CREATE)["idempotencyHeader"] = "X-Idempotency-Token";
		document.Operation(CREATE)["headers"] = new JsonObject { ["x-idempotency-token"] = "a" };

		Load(document);
	}

	[Theory]
	[InlineData("X Y")]
	[InlineData("X:Y")]
	[InlineData("X\r\nY")]
	[InlineData("")]
	public void Load_HeaderNameThatIsNoToken_IsRefused(string header)
	{
		Refused(d => d.Operation(LIST)["headers"]![header] = "a", LIST, "headers");
		Refused(d => d.Operation(CREATE)["idempotencyHeader"] = header, CREATE, "idempotencyHeader");
	}

	[Fact]
	public void Load_HeaderValueWithALineBreak_IsRefused() => Refused(d => d.Operation(LIST)["headers"]!["X-A"] = "a\r\nb", LIST, "headers.X-A");

	// The value shapes a definition must not hold: an authorization scheme with its value, a JSON Web Token, a private key block and well known key prefixes.
	// The samples are made up and built from parts, so that no scanner takes this file for a leak.
	public static TheoryData<string> Secrets() => new()
	{
		"Bearer " + "abcdefgh12345678",
		"basic " + "dXNlcjpwYXNzd29yZA==",
		"Token " + "0123456789abcdef",
		"Bearer%20" + "abcdefgh12345678",
		"eyJhbGciOiJIUzI1NiJ9" + ".eyJzdWIiOiIxIn0." + "c2lnbmF0dXJl",
		"-----BEGIN " + "RSA PRIVATE KEY-----",
		"sk-" + new string('a', 32),
		"sk_live_" + new string('a', 24),
		"ghp_" + new string('a', 36),
		"github_pat_" + new string('a', 40),
		"glpat-" + new string('a', 20),
		"xoxb-" + "1234567890-abcdef",
		"AKIA" + "ABCDEFGHIJKLMNOP",
		"AIza" + new string('a', 35),
	};

	[Theory]
	[MemberData(nameof(Secrets))]
	public void Load_SecretLiteral_IsRefusedWithoutRepeatingIt(string secret)
	{
		AssertHidden(Refused(d => d.Operation(LIST)["headers"]!["X-A"] = secret, LIST, "headers.X-A"), secret);
		AssertHidden(Refused(d => d.Operation(LIST)["query"]!["q"] = secret, LIST, "query.q"), secret);
		AssertHidden(Refused(d => d.Operation(CREATE)["path"] = "v1/" + secret, CREATE, "path"), secret);
		AssertHidden(Refused(d => d.Operation(CREATE)["body"] = $"{{ a: '{secret}' }}", CREATE, "body"), secret);
	}

	[Theory]
	[InlineData("token")]
	[InlineData("api_key")]
	[InlineData("client_secret")]
	[InlineData("Signature")]
	[InlineData("sessionId")]
	public void Load_LiteralOfACredentialLikeQueryParameter_IsRefused(string name)
	{
		const string VALUE = "plainvalue";

		AssertHidden(Refused(d => d.Operation(LIST)["query"]![name] = VALUE, LIST, $"query.{name}"), VALUE);
	}

	[Fact]
	public void Load_PlaceholderOfACredentialLikeQueryParameter_IsAccepted()
	{
		JsonObject document = Valid();
		document.Operation(LIST)["query"]!["pageToken"] = "{name}";

		Load(document);
	}

	[Theory]
	[InlineData("query", "q", "{missing}")]
	[InlineData("headers", "X-A", "{missing}")]
	[InlineData("query", "q", "a-{name}")]
	[InlineData("headers", "X-A", "{name}{name}")]
	public void Load_UnknownOrEmbeddedPlaceholder_IsRefused(string at, string name, string value)
		=> Refused(d => d.Operation(LIST)[at]![name] = value, LIST, $"{at}.{name}");

	[Fact]
	public void Load_FixedTextWithJsonBraces_IsAccepted()
	{
		JsonObject document = Valid();
		document.Operation(LIST)["query"]!["filter"] = "{\"active\":true}";

		Load(document);
	}

	[Theory]
	[InlineData("v1/{missing}")]
	[InlineData("v1/{name}")]
	public void Load_PathPlaceholderThatIsNotARequiredArgument_IsRefused(string path) => Refused(d => d.Operation(LIST)["path"] = path, LIST, "path");

	[Fact]
	public void Load_PlaceholderWithoutAnInputSchema_IsRefused()
		=> Refused(d =>
		{
			JsonObject operation = d.Operation(CREATE);
			operation.Remove("input");
			operation["query"] = new JsonObject { ["q"] = "{name}" };
		}, CREATE, "query.q");

	[Theory]
	[InlineData("POST", false, null)]
	[InlineData("PUT", false, null)]
	[InlineData("PATCH", false, null)]
	[InlineData("DELETE", false, null)]
	public void Load_RetryOfAWriteThatCannotBeRepeated_IsRefused(string method, bool idempotent, string? header)
	{
		foreach (string status in (string[])["429", "500-599"])
		{
			Refused(d => Write(d, method, idempotent, header, status), CREATE, $"errors.{status}");
		}
	}

	[Theory]
	[InlineData("GET", false, null)]
	[InlineData("HEAD", false, null)]
	[InlineData("OPTIONS", false, null)]
	[InlineData("POST", true, null)]
	[InlineData("POST", false, "Idempotency-Key")]
	public void Load_RetryOfACallThatCanBeRepeated_IsAccepted(string method, bool idempotent, string? header)
	{
		JsonObject document = Valid();
		Write(document, method, idempotent, header, "500-599");

		Load(document);
	}

	[Theory]
	[InlineData("abc")]
	[InlineData("99")]
	[InlineData("600")]
	[InlineData("500-499")]
	[InlineData("400-600")]
	[InlineData("4xx")]
	public void Load_StatusThatIsNoStatusOrRange_IsRefused(string status)
		=> Refused(d => d.Operation(LIST)["errors"]![status] = new JsonObject { ["outcome"] = "fail" }, LIST, $"errors.{status}");

	[Fact]
	public void Load_RangesThatCrossEachOther_AreRefused()
	{
		JsonObject document = Valid();
		document.Operation(LIST)["errors"] = new JsonObject
		{
			["400-450"] = new JsonObject { ["outcome"] = "fail" },
			["440-499"] = new JsonObject { ["outcome"] = "empty" },
		};

		Refused(document.ToJsonString());
	}

	[Theory]
	[InlineData("ignore")]
	[InlineData("0")]
	public void Load_UnknownOutcome_IsRefused(string outcome) => Refused(d => d.Operation(LIST)["errors"]!["404"]!["outcome"] = outcome, LIST, "errors.404.outcome");

	[Fact]
	public void Load_NumberForAnEnum_IsRefused()
	{
		Refused(d => d.Operation(LIST)["errors"]!["404"]!["outcome"] = 0, LIST, "errors.404.outcome");
		Refused(d => d.Operation(LIST)["paging"]!["style"] = 0, LIST, "paging.style");
	}

	[Fact]
	public void Load_PagingOfAnotherMethod_IsRefused()
		=> Refused(d => d.Operation(CREATE)["paging"] = new JsonObject { ["style"] = "linkHeader", ["maxPages"] = 1, ["maxItems"] = 1 }, CREATE, "paging");

	[Theory]
	[InlineData("maxPages")]
	[InlineData("maxItems")]
	public void Load_PagingWithoutALimit_IsRefused(string member) => Refused(d => d.Operation(LIST)["paging"]!.AsObject().Remove(member), LIST, $"paging.{member}");

	[Theory]
	[InlineData("maxPages", 1000)]
	[InlineData("pageSize", 1000)]
	[InlineData("maxItems", 100000)]
	public void Load_PagingLimit_IsAcceptedAtItsMaximumAndRefusedAbove(string member, int maximum)
	{
		JsonObject document = Valid();
		document.Operation(LIST)["paging"]![member] = maximum;
		Load(document);

		Refused(d => d.Operation(LIST)["paging"]![member] = maximum + 1, LIST, $"paging.{member}");
		Refused(d => d.Operation(LIST)["paging"]![member] = 0, LIST, $"paging.{member}");
	}

	[Theory]
	[InlineData("offset", "parameter")]
	[InlineData("pageNumber", "parameter")]
	[InlineData("cursor", "parameter")]
	[InlineData("cursor", "next")]
	[InlineData("nextLink", "next")]
	public void Load_PagingStyleWithoutWhatItNeeds_IsRefused(string style, string member)
		=> Refused(d =>
		{
			JsonObject paging = d.Operation(LIST)["paging"]!.AsObject();
			paging["style"] = style;
			paging.Remove(member);
		}, LIST, $"paging.{member}");

	[Theory]
	[InlineData("pattern", "input.pattern")]
	[InlineData("$ref", "input.$ref")]
	[InlineData("oneOf", "input.oneOf")]
	public void Load_UnknownSchemaKeyword_IsRefused(string keyword, string member) => Refused(d => d.Operation(CREATE)["input"]![keyword] = "a", CREATE, member);

	[Fact]
	public void Load_UnknownKeywordInANestedSchema_IsRefused()
	{
		Refused(d => d.Operation(CREATE)["input"]!["properties"]!["name"]!["format"] = "email", CREATE, "input.properties.name.format");
		Refused(d => d.Operation(LIST)["output"]!["schema"]!["items"]!["default"] = 1, LIST, "output.schema.items.default");
	}

	[Theory]
	[InlineData("type", "\"text\"")]
	[InlineData("type", "[]")]
	[InlineData("type", "[1]")]
	[InlineData("type", "\"array\"")]
	[InlineData("properties", "[]")]
	[InlineData("properties", "{\"a\":true}")]
	[InlineData("required", "\"a\"")]
	[InlineData("required", "[1]")]
	[InlineData("enum", "[]")]
	[InlineData("enum", "1")]
	[InlineData("items", "[{}]")]
	[InlineData("additionalProperties", "1")]
	[InlineData("minLength", "-1")]
	[InlineData("maxLength", "1.5")]
	[InlineData("minimum", "\"1\"")]
	[InlineData("maximum", "true")]
	[InlineData("title", "1")]
	[InlineData("description", "[]")]
	[InlineData("writeOnly", "\"true\"")]
	public void Load_SchemaKeywordWithAWrongValue_IsRefused(string keyword, string value)
	{
		JsonObject document = Valid();
		document.Operation(CREATE)["input"]![keyword] = JsonNode.Parse(value);

		RestConnectorDefinitionException refusal = Refused(document.ToJsonString());

		Assert.StartsWith($"input.{keyword}", refusal.Member, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_SchemaThatIsNoObject_IsRefused() => Refused(d => d.Operation(CREATE)["input"] = 1, CREATE, "input");

	[Theory]
	[InlineData(32, true)]
	[InlineData(33, false)]
	public void Load_SchemaDepth_IsCappedAt32(int depth, bool loads)
	{
		JsonObject schema = new() { ["type"] = "string" };
		for (int level = 1; level < depth; level++)
		{
			schema = new JsonObject { ["type"] = "array", ["items"] = schema };
		}

		JsonObject document = Valid();
		document.Operation(LIST)["output"]!["schema"] = schema;

		if (loads)
		{
			Load(document);
		}
		else
		{
			Assert.Equal(LIST, Refused(document.ToJsonString()).Operation);
		}
	}

	[Theory]
	[InlineData("query", 101)]
	[InlineData("headers", 101)]
	public void Load_MoreParametersThanTheCap_IsRefused(string at, int count)
	{
		JsonObject parameters = [];
		for (int index = 0; index < count; index++)
		{
			parameters[$"p{index}"] = "a";
		}

		Refused(d => d.Operation(LIST)[at] = parameters.DeepClone(), LIST, at);
	}

	[Fact]
	public void Load_MoreOperationsThanTheCap_IsRefused()
		=> Refused(d =>
		{
			JsonObject operations = d["operations"]!.AsObject();
			for (int index = 0; index < 1000; index++)
			{
				operations[$"o{index}"] = new JsonObject { ["method"] = "GET", ["path"] = "v1" };
			}
		}, null, "operations");

	private static void Write(JsonObject document, string method, bool idempotent, string? header, string status)
	{
		JsonObject operation = document.Operation(CREATE);
		operation["method"] = method;
		operation["idempotent"] = idempotent;
		operation["idempotencyHeader"] = header;
		operation["errors"] = new JsonObject { [status] = new JsonObject { ["outcome"] = "retry" } };
	}

	private static void Set(JsonObject operation, string at, string value)
	{
		string[] names = at.Split('.');
		JsonNode target = operation;
		foreach (string name in names[..^1])
		{
			target = target[name]!;
		}

		target[names[^1]] = value;
	}

	private static void AssertHidden(RestConnectorDefinitionException refusal, string value) => Assert.DoesNotContain(value, refusal.ToString(), StringComparison.Ordinal);
}
