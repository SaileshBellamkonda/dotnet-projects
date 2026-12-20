// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the capability reader on hostile answers: what is kept is bounded, the truncation flag says when something was left out, and no failure carries text of the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection owns and disposes the exchange.")]
public sealed class RestConfCapabilityHostileTests
{
	private const string JSON = "application/yang-data+json";

	private const string XML = "application/yang-data+xml";

	private static string Modules(string entries) => $$$"""{"ietf-yang-library:yang-library":{"module-set":[{"name":"a","module":[{{{entries}}}]}]}}""";

	private static async Task<RestConfCapabilities> ReadAsync(string library, string type = JSON, string monitoring = "")
	{
		await using RestConfConnection connection = new(new FakeExchange(library, type, monitoring), "https://device.invalid", "/restconf");
		return await RestConfCapabilityReader.ReadAsync(connection, new RestConfOptions(), NullLogger.Instance, TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Verifies that 50,000 modules are cut at the bound, and that the same module is kept once.
	/// </summary>
	[Fact]
	public async Task ManyModules_AreCut()
	{
		string many = string.Join(',', Enumerable.Range(0, 50_000).Select(static index => $$"""{"name":"m{{index}}","namespace":"urn:m"}"""));

		RestConfCapabilities capabilities = await ReadAsync(Modules(many));
		RestConfCapabilities twice = await ReadAsync(Modules("""{"name":"a","revision":"2020-01-01"},{"name":"a","revision":"2020-01-01"}"""));

		Assert.Equal(4096, capabilities.Modules.Count);
		Assert.True(capabilities.Truncated);
		_ = Assert.Single(twice.Modules);
		Assert.False(twice.Truncated);
	}

	/// <summary>
	/// Verifies that names that are too long or missing are left out and flagged, and that too many capabilities are cut.
	/// </summary>
	[Fact]
	public async Task LongTexts_AreLeftOut()
	{
		string name = new('x', 1 << 20);
		string uris = string.Join(',', Enumerable.Range(0, 600).Select(static index => $"\"urn:{index}\""));

		RestConfCapabilities capabilities = await ReadAsync(
			Modules($$$"""{"name":"{{{name}}}"},{"revision":"2020-01-01"},{"name":"ok","revision":"{{{name}}}","namespace":"{{{name}}}"}"""),
			monitoring: $$$"""{"ietf-restconf-monitoring:capabilities":{"capability":["{{{name}}}",{{{uris}}}]}}""");

		RestConfModule module = Assert.Single(capabilities.Modules);
		Assert.Equal(("ok", null, null), (module.Name, module.Revision, module.Namespace));
		Assert.Equal(512, capabilities.Capabilities.Count);
		Assert.All(capabilities.Capabilities, static uri => Assert.StartsWith("urn:", uri, StringComparison.Ordinal));
		Assert.True(capabilities.Truncated);
	}

	/// <summary>
	/// Verifies that an answer of the wrong shape or type yields an empty set with the flag, without a failure.
	/// </summary>
	/// <param name="body">The body.</param>
	/// <param name="type">Its content type.</param>
	[Theory]
	[InlineData("""{"canary":1}""", JSON)]
	[InlineData("""{"ietf-yang-library:yang-library":"canary"}""", JSON)]
	[InlineData("""{"ietf-yang-library:yang-library":{"module-set":{"module":"canary"},"datastore":[1]}}""", JSON)]
	[InlineData("canary", JSON)]
	[InlineData("<canary xmlns=\"urn:x\"/>", XML)]
	[InlineData("canary", "text/html")]
	public async Task AnAnswerOfTheWrongShape_YieldsAnEmptySet(string body, string type)
	{
		RestConfCapabilities capabilities = await ReadAsync(body, type);

		Assert.Empty(capabilities.Modules);
		Assert.Empty(capabilities.Datastores);
		Assert.True(capabilities.Truncated);
	}

	/// <summary>
	/// Verifies that the library of a device that speaks XML is read, with a datastore named by a prefixed identity.
	/// </summary>
	[Fact]
	public async Task AnXmlLibrary_IsRead()
	{
		const string Library = "<yang-library xmlns=\"urn:ietf:params:xml:ns:yang:ietf-yang-library\"><module-set><name>a</name><module><name>ex</name><namespace>urn:ex</namespace></module></module-set>"
			+ "<datastore><name xmlns:ds=\"urn:ietf:params:xml:ns:yang:ietf-datastores\">ds:operational</name></datastore></yang-library>";

		RestConfCapabilities capabilities = await ReadAsync(Library, XML);

		Assert.Equal("ex", Assert.Single(capabilities.Modules).Name);
		Assert.Equal(["ietf-datastores:operational"], capabilities.Datastores);
		Assert.False(capabilities.Truncated);
	}

	// Answers the library resource with the given body, the monitoring resource with another, and everything else with 404.
	private sealed class FakeExchange(string library, string type, string monitoring) : IRestConfExchange
	{
		public Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken)
		{
			string path = request.Address!.AbsolutePath;
			(string body, string contentType) = path.EndsWith(":yang-library", StringComparison.Ordinal) ? (library, type)
				: path.EndsWith("/capabilities", StringComparison.Ordinal) ? (monitoring, JSON) : (string.Empty, JSON);
			return Task.FromResult(body.Length == 0
				? new RestConfMessage { StatusCode = 404 }
				: new RestConfMessage { StatusCode = 200, Headers = RestConfMessage.HeadersOf(("Content-Type", contentType)), Body = Encoding.UTF8.GetBytes(body) });
		}

		public void Dispose()
		{
		}
	}
}
