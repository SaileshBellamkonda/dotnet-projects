// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the OpenAPI document is a usable contract, because three clients are generated from it.
/// </summary>
/// <remarks>
/// <strong>An empty or malformed document is the failure mode worth guarding.</strong> Hand-rolled
/// <c>async context =&gt; …</c> handlers over raw <c>HttpContext</c> produce a document with no schemas at all, and
/// nothing about that fails: the API serves every request correctly and the document is served too, just useless.
/// The three generated clients would then be empty rather than broken, which is harder to notice.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpenApiDocumentTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Document_IsServed_AndDescribesEveryMappedOperation()
	{
		JsonElement document = await FetchDocumentAsync().ConfigureAwait(true);

		JsonElement paths = document.GetProperty("paths");
		Assert.NotEmpty(paths.EnumerateObject());

		List<string> operationIds = [.. EnumerateOperations(paths)
			.Select(operation => operation.TryGetProperty("operationId", out JsonElement id) ? id.GetString() : null)
			.Where(id => !string.IsNullOrEmpty(id))
			.Select(id => id!)];

		// One id per operation, and all distinct. A duplicate makes a client generator either overwrite a method or
		// mangle a name, and which of the two it does is generator-specific -- so all three generated clients would
		// disagree about the API surface.
		Assert.Equal(EnumerateOperations(paths).Count(), operationIds.Count);
		Assert.Equal(operationIds.Count, operationIds.Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Document_DeclaresTheTaskHubRouteParameter()
	{
		// The multi-tenant segment has to reach the generated clients as a parameter. If it were absent from the
		// document, every generated method would build a URL with a literal "{taskHub}" in it.
		JsonElement document = await FetchDocumentAsync().ConfigureAwait(true);

		bool declaresTaskHub = EnumerateOperations(document.GetProperty("paths"))
			.Any(operation => operation.TryGetProperty("parameters", out JsonElement parameters)
				&& parameters.EnumerateArray().Any(parameter =>
					parameter.TryGetProperty("name", out JsonElement name)
					&& string.Equals(name.GetString(), "taskHub", StringComparison.Ordinal)));

		Assert.True(declaresTaskHub, "No operation declares the {taskHub} route parameter.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Document_ContainsNoIntegerBackedEnum()
	{
		// Enums serialize as strings so the document emits `enum: ["Completed", ...]`. The integer form produces
		// unnamed constants in three languages at once, and it is a global JSON setting -- so one wrong option
		// silently degrades every schema rather than one.
		//
		// Corruption-checked twice, and worth recording what it showed: removing the GLOBAL string converter does
		// NOT break this, because WorkflowStatus carries its own type-level JsonStringEnumConverter and defends
		// itself. The global setting is redundancy here, not the mechanism. What this test really guards is a FUTURE
		// enum reaching a DTO without that attribute -- so it asserts below that at least one string enum is present,
		// or it would go quietly vacuous again the moment the schema shape changed.
		JsonElement document = await FetchDocumentAsync().ConfigureAwait(true);

		List<string> integerEnums = [.. FindIntegerEnums(document, path: "$")];

		Assert.True(integerEnums.Count == 0, $"Integer-backed enums in the document:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", integerEnums)}");

		// The vacuity guard. Without this, a document that stopped emitting enums at all would pass forever.
		Assert.Contains("\"Completed\"", document.GetRawText(), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Document_DeclaresTheRealStatusCodes_NotJust500()
	{
		// ProblemHttpResult populates its metadata from a static member that cannot see the statusCode passed at the
		// call site, so every TypedResults.Problem(..., 501) documents itself as a 500. Left alone, all three
		// generated clients would be unable to tell "not implemented" or "bad request" from a server crash -- and
		// nothing would fail, because the API still behaves correctly. Only the document is wrong.
		JsonElement document = await FetchDocumentAsync().ConfigureAwait(true);

		HashSet<string> declared = [.. EnumerateOperations(document.GetProperty("paths"))
			.Where(operation => operation.TryGetProperty("responses", out _))
			.SelectMany(operation => operation.GetProperty("responses").EnumerateObject().Select(response => response.Name))];

		Assert.Contains("501", declared);
		Assert.Contains("400", declared);
		Assert.Contains("401", declared);
		Assert.Contains("403", declared);
		Assert.Contains("409", declared);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Document_RequiresTheBodyAndTheIdsOfAnEntityCleanup()
	{
		// The operation, its status codes and its id are what the contract golden pins; that the ids are required is only
		// visible here. A generated client built from a document without it would let a caller leave them out.
		JsonElement document = await FetchDocumentAsync().ConfigureAwait(true);

		JsonElement body = document.GetProperty("paths").GetProperty("/v1/api/{taskHub}/entities/cleanup/apply").GetProperty("post").GetProperty("requestBody");
		string reference = body.GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString()!;
		JsonElement schema = document.GetProperty("components").GetProperty("schemas").GetProperty(reference[(reference.LastIndexOf('/') + 1)..]);

		Assert.True(body.GetProperty("required").GetBoolean());
		Assert.Contains("instanceIds", schema.GetProperty("required").EnumerateArray().Select(static name => name.GetString()));
	}

	private static async Task<JsonElement> FetchDocumentAsync()
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using HttpClient client = factory.CreateClient();

		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		return JsonDocument.Parse(json).RootElement.Clone();
	}

	private static IEnumerable<JsonElement> EnumerateOperations(JsonElement paths)
		=> paths.EnumerateObject()
			.SelectMany(path => path.Value.EnumerateObject())
			.Where(operation => operation.Value.ValueKind == JsonValueKind.Object)
			.Select(operation => operation.Value);

	/// <summary>Walks the document reporting every schema whose <c>enum</c> holds numbers.</summary>
	/// <param name="element">The element to walk.</param>
	/// <param name="path">The JSON path walked so far, used to name a finding.</param>
	/// <returns>A description of each integer-backed enum found.</returns>
	private static IEnumerable<string> FindIntegerEnums(JsonElement element, string path)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				if (element.TryGetProperty("enum", out JsonElement values)
					&& values.ValueKind == JsonValueKind.Array
					&& values.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.Number))
				{
					yield return path;
				}

				foreach (JsonProperty property in element.EnumerateObject())
				{
					foreach (string found in FindIntegerEnums(property.Value, $"{path}.{property.Name}"))
					{
						yield return found;
					}
				}

				break;

			case JsonValueKind.Array:
				int index = 0;
				foreach (JsonElement item in element.EnumerateArray())
				{
					foreach (string found in FindIntegerEnums(item, $"{path}[{index}]"))
					{
						yield return found;
					}

					index++;
				}

				break;

			default:
				break;
		}
	}
}
