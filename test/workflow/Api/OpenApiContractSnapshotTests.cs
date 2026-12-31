// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// Fails when the API's public contract changes without the change being acknowledged.
/// </summary>
/// <remarks>
/// <strong>A shape snapshot, not a document snapshot, and the difference is what makes it usable.</strong>
/// Snapshotting the whole OpenAPI JSON would fail on every ASP.NET Core patch that reorders a key, renames a
/// generated schema, or adjusts a description — noise that trains people to regenerate the golden without reading
/// it, which is strictly worse than having no gate. What is captured instead is exactly what breaks a generated
/// client: the set of operations, their verbs and paths, their operationIds, and the status codes each declares.
/// <para>
/// When this fails, read the diff before regenerating. A removed operationId, a changed path, or a dropped status
/// code is a breaking change for all three generated clients and needs a version bump, not a new golden.
/// </para>
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpenApiContractSnapshotTests
{
	private const string GOLDEN_FILE = "Goldens/OpenApiContract.txt";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublicContract_MatchesTheAcknowledgedShape()
	{
		string actual = await DescribeContractAsync().ConfigureAwait(true);
		string goldenPath = Path.Combine(AppContext.BaseDirectory, GOLDEN_FILE);

		Assert.True(File.Exists(goldenPath), $"Contract golden missing at '{goldenPath}'. Expected shape:{Environment.NewLine}{actual}");

		string expected = (await File.ReadAllTextAsync(goldenPath, TestContext.Current.CancellationToken).ConfigureAwait(true))
			.ReplaceLineEndings();

		Assert.Equal(expected.Trim(), actual.Trim(), ignoreLineEndingDifferences: true);
	}

	/// <summary>Renders the contract as a stable, sorted, human-readable summary.</summary>
	/// <returns>One line per operation, sorted so an unrelated reordering cannot produce a diff.</returns>
	private static async Task<string> DescribeContractAsync()
	{
		// Store, admin, approvals, schedules, limits and a webhook enabled, not just the control plane: the golden pins the whole published
		// contract, and those routes are part of it once a host opts in.
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		settings["WorkflowApi:EnableAdmin"] = "true";
		settings["WorkflowApi:EnableApprovals"] = "true";
		settings["WorkflowApi:EnableSchedules"] = "true";
		settings["WorkflowApi:EnableLimits"] = "true";
		settings["WorkflowApi:EnableConnectors"] = "true";
		settings["WorkflowApi:EnableConnectorPublishing"] = "true";
		settings["WorkflowApi:Webhooks:ci:TaskHub"] = "default";
		settings["WorkflowApi:Webhooks:ci:Scheme"] = "GitHub";
		settings["WorkflowApi:Webhooks:ci:Secret"] = "secret:env:UNUSED_HOOK_SECRET";
		settings["WorkflowApi:Webhooks:ci:WorkflowName"] = "Order";

		using WorkflowApiFactory factory = new(settings);
		using HttpClient client = factory.CreateClient();
		List<string> lines = [];
		await AddOperationsAsync(client, lines, static _ => true).ConfigureAwait(true);

		// The sample host maps no chat route, so those come from a host that maps both.
		using ChatTestHost chat = new();
		chat.Options.Teams = new WorkflowChatProviderOptions { Connection = "teams" };
		using HttpClient chatClient = chat.CreateClient();
		await AddOperationsAsync(chatClient, lines, static path => path.Contains("/chat/", StringComparison.Ordinal)).ConfigureAwait(true);

		lines.Sort(StringComparer.Ordinal);

		StringBuilder builder = new();
		foreach (string line in lines)
		{
			builder.AppendLine(line);
		}

		return builder.ToString().ReplaceLineEndings();
	}

	/// <summary>Adds one line per operation of the document a host serves.</summary>
	/// <param name="client">A client of the host.</param>
	/// <param name="lines">The lines to add to.</param>
	/// <param name="include">Which paths to take.</param>
	/// <returns>A task.</returns>
	private static async Task AddOperationsAsync(HttpClient client, List<string> lines, Func<string, bool> include)
	{
		using HttpResponseMessage response = await client
			.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(json);

		foreach (JsonProperty path in document.RootElement.GetProperty("paths").EnumerateObject().Where(path => include(path.Name)))
		{
			foreach (JsonProperty operation in path.Value.EnumerateObject())
			{
				if (operation.Value.ValueKind != JsonValueKind.Object)
				{
					continue;
				}

				string operationId = operation.Value.TryGetProperty("operationId", out JsonElement id)
					? id.GetString() ?? "<none>"
					: "<none>";

				string codes = operation.Value.TryGetProperty("responses", out JsonElement responses)
					? string.Join(',', responses.EnumerateObject().Select(r => r.Name).Order(StringComparer.Ordinal))
					: string.Empty;

				lines.Add(string.Create(
					CultureInfo.InvariantCulture,
					$"{operation.Name.ToUpperInvariant(),-6} {path.Name} -> {operationId} [{codes}]"));
			}
		}
	}
}
