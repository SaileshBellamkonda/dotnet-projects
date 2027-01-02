// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Rest.Internal;

namespace GoldBull.Workflow.Steps.Rest;

// Arguments are untrusted. The expectations are what RFC 3986 asks of an encoded segment or query part and RFC 9110 of a header
// value, and the rule that a value cannot leave the place its placeholder gives it.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestRequestTests
{
	private static readonly Uri _base = new("https://api.example.test/base/");

	[Theory]
	[InlineData("abc", "v1/items/abc/detail")]
	[InlineData("a b", "v1/items/a%20b/detail")]
	[InlineData("a/b", "v1/items/a%2Fb/detail")]
	[InlineData("a?b", "v1/items/a%3Fb/detail")]
	[InlineData("a#b", "v1/items/a%23b/detail")]
	[InlineData("100%", "v1/items/100%25/detail")]
	[InlineData("https://evil.example/x", "v1/items/https%3A%2F%2Fevil.example%2Fx/detail")]
	public void Build_PathValue_IsOneEncodedSegment(string value, string expected)
		=> Assert.Equal(_base.AbsoluteUri + expected, Send(Get(), Arguments(new { id = value })).RequestUri!.AbsoluteUri);

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("../admin")]
	[InlineData("a/../../admin")]
	[InlineData("a\\..\\b")]
	[InlineData("%2e%2e")]
	[InlineData("%252e%252e%252f")]
	public void Build_PathValueThatWouldLeaveItsSegment_IsRefused(string value)
		=> Assert.Throws<ArgumentException>(() => Send(Get(), Arguments(new { id = value })));

	[Fact]
	public void Build_NumberAndBooleanInThePath_AreWrittenAsJson()
	{
		Assert.EndsWith("v1/items/42/detail", Send(Get(), Arguments(new { id = 42 })).RequestUri!.AbsoluteUri, StringComparison.Ordinal);
		Assert.EndsWith("v1/items/true/detail", Send(Get(), Arguments(new { id = true })).RequestUri!.AbsoluteUri, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"id":null}""")]
	[InlineData("""{"id":["a"]}""")]
	[InlineData("""{"id":{"a":1}}""")]
	public void Build_PathWithoutAScalar_IsRefused(string arguments)
		=> Assert.Throws<ArgumentException>(() => Send(Get(), JsonElement.Parse(arguments)));

	[Theory]
	[InlineData("a&admin=true", "a%26admin%3Dtrue")]
	[InlineData("a=b", "a%3Db")]
	[InlineData("a+b", "a%2Bb")]
	[InlineData("50%", "50%25")]
	[InlineData("../x", "..%2Fx")]
	[InlineData("#", "%23")]
	public void Build_QueryValue_CannotAddOrRepeatAParameter(string value, string expected)
	{
		RestOperationDefinition operation = Get() with { Query = new Dictionary<string, string> { ["q&="] = "{q}", ["fixed"] = "a b" } };

		Uri address = Send(operation, Arguments(new { id = "1", q = value })).RequestUri!;

		Assert.Equal($"?q%26%3D={expected}&fixed=a%20b", address.Query);
	}

	[Fact]
	public void Build_AbsentOrNullQueryArgument_IsLeftOut()
	{
		RestOperationDefinition operation = Get() with { Query = new Dictionary<string, string> { ["a"] = "{a}", ["b"] = "{b}" } };

		Assert.Equal(string.Empty, Send(operation, Arguments(new { id = "1", b = (string?)null })).RequestUri!.Query);
	}

	[Theory]
	[InlineData("""["a"]""")]
	[InlineData("""{"a":1}""")]
	public void Build_QueryValueThatIsNoScalar_IsRefused(string value)
	{
		RestOperationDefinition operation = Get() with { Query = new Dictionary<string, string> { ["a"] = "{a}" } };

		Assert.Throws<ArgumentException>(() => Send(operation, JsonElement.Parse($$"""{"id":"1","a":{{value}}}""")));
	}

	[Theory]
	[InlineData("a\\r\\nX-Evil: 1")]
	[InlineData("a\\nb")]
	[InlineData("a\\u0000")]
	[InlineData("a\\tb")]
	[InlineData("caf\\u00e9")]
	public void Build_HeaderValueThatIsNoPlainText_IsRefused(string escaped)
	{
		RestOperationDefinition operation = Get() with { Headers = new Dictionary<string, string> { ["X-A"] = "{a}" } };

		ArgumentException refusal = Assert.Throws<ArgumentException>(() => Send(operation, JsonElement.Parse($$"""{"id":"1","a":"{{escaped}}"}""")));

		Assert.DoesNotContain("Evil", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Build_Post_SendsTheArgumentsNotUsedElsewhere()
	{
		RestOperationDefinition operation = new()
		{
			Method = "POST",
			Path = "v1/items/{id}",
			Query = new Dictionary<string, string> { ["q"] = "{q}" },
			Headers = new Dictionary<string, string> { ["X-A"] = "{a}", ["Content-Type"] = "application/merge-patch+json" },
		};

		using HttpRequestMessage message = Send(operation, Arguments(new { id = "1", q = "2", a = "3", name = "n", tags = new List<int> { 1 } }));

		Assert.Equal("""{"name":"n","tags":[1]}""", await Body(message));
		Assert.Equal("application/merge-patch+json", message.Content!.Headers.ContentType!.MediaType);
		Assert.Equal("3", Assert.Single(message.Headers.GetValues("X-A")));
	}

	[Fact]
	public async Task Build_BodyExpression_IsEvaluatedOverTheArguments()
	{
		RestOperationDefinition operation = new() { Method = "PUT", Path = "v1", Body = "{ customer: { name: name } }" };

		using HttpRequestMessage message = Send(operation, Arguments(new { name = "n", other = 1 }));

		Assert.Equal("""{"customer":{"name":"n"}}""", await Body(message));
		Assert.Equal("application/json", message.Content!.Headers.ContentType!.MediaType);
	}

	[Theory]
	[InlineData("GET")]
	[InlineData("DELETE")]
	[InlineData("POST")]
	public void Build_NothingToSend_HasNoBody(string method)
	{
		RestOperationDefinition operation = new() { Method = method, Path = "v1/{id}" };

		using HttpRequestMessage message = Send(operation, Arguments(new { id = "1" }));

		Assert.Null(message.Content);
	}

	[Fact]
	public void Build_UnusedArgumentOfAGet_IsNotSent()
	{
		using HttpRequestMessage message = Send(Get(), Arguments(new { id = "1", more = 2 }));

		Assert.Null(message.Content);
		Assert.Equal(string.Empty, message.RequestUri!.Query);
	}

	[Theory]
	[InlineData("GET", null, ConnectionRetryMode.Default)]
	[InlineData("HEAD", null, ConnectionRetryMode.Default)]
	[InlineData("OPTIONS", null, ConnectionRetryMode.Default)]
	[InlineData("POST", null, ConnectionRetryMode.Never)]
	[InlineData("PUT", null, ConnectionRetryMode.Never)]
	[InlineData("DELETE", null, ConnectionRetryMode.Never)]
	[InlineData("POST", "k1", ConnectionRetryMode.Default)]
	public void Build_RetryMode_LetsAWriteBeRepeatedOnlyWithAKey(string method, string? key, ConnectionRetryMode expected)
	{
		RestOperationDefinition operation = new() { Method = method, Path = "v1", Idempotent = true, IdempotencyHeader = "Idempotency-Key" };

		using HttpRequestMessage message = Send(operation, Arguments(new { }), key);

		Assert.True(message.Options.TryGetValue(ConnectionRequestOptions.RetryMode, out ConnectionRetryMode mode));
		Assert.Equal(expected, mode);
		Assert.Equal(key is not null, message.Options.TryGetValue(ConnectionRequestOptions.IdempotencyKey, out string? sent));
		Assert.Equal(key, sent);
		Assert.Equal(key, message.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? values) ? Assert.Single(values) : null);
	}

	[Theory]
	[InlineData(null, "k1")]
	[InlineData("Idempotency-Key", " ")]
	[InlineData("Idempotency-Key", "a\r\nb")]
	public void Build_KeyThatCannotBeSent_IsRefused(string? header, string key)
	{
		RestOperationDefinition operation = new() { Method = "POST", Path = "v1", IdempotencyHeader = header };

		Assert.Throws<ArgumentException>(() => Send(operation, Arguments(new { }), key));
	}

	private static RestOperationDefinition Get() => new() { Method = "GET", Path = "v1/items/{id}/detail" };

	private static JsonElement Arguments(object arguments) => JsonSerializer.SerializeToElement(arguments);

	private static HttpRequestMessage Send(RestOperationDefinition operation, JsonElement arguments, string? key = null)
	{
		RestRequest request = RestRequest.Build(operation, arguments, key);
		try
		{
			return request.CreateMessage(HttpMethod.Parse(operation.Method), ConnectionRequestUri.Create("crm", _base, request.PathAndQuery));
		}
		catch (ConnectionException)
		{
			// The step reports the refusal of the request URI as one of the arguments.
			throw new ArgumentException("The path is refused.", nameof(arguments));
		}
	}

	private static async Task<string> Body(HttpRequestMessage message)
		=> Encoding.UTF8.GetString(await message.Content!.ReadAsByteArrayAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
}
