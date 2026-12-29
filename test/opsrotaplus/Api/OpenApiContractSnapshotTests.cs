// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.OpsRotaPlus.Api.Client;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Pins the published contract: the route, the operation id and the status codes of every operation. A change of the
/// golden is a change for every caller of the API.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiContractSnapshotTests
{
	private const string GOLDEN_FILE = "Goldens/OpenApiContract.txt";

	private const string DOCUMENT = "/opsrotaplus/v1/openapi/opsrotaplus.json";

	[Fact]
	public async Task PublicContract_MatchesTheAcknowledgedShape()
	{
		string actual = await DescribeContractAsync().ConfigureAwait(true);
		string goldenPath = Path.Combine(AppContext.BaseDirectory, GOLDEN_FILE);

		Assert.True(File.Exists(goldenPath), $"Contract golden missing at '{goldenPath}'. Expected shape:{Environment.NewLine}{actual}");

		string expected = (await File.ReadAllTextAsync(goldenPath, TestContext.Current.CancellationToken).ConfigureAwait(true)).ReplaceLineEndings();

		Assert.Equal(expected.Trim(), actual.Trim(), ignoreLineEndingDifferences: true);
	}

	[Fact]
	public async Task TheDocument_NeedsTheReadScope_AndLeavesOutTheAcknowledgeLink()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);
		using HttpClient anonymous = host.Client();
		using HttpClient reader = host.Client("alice", OpsRotaPlusApiPolicyNames.READ);

		using HttpResponseMessage refused = await anonymous.GetAsync(new Uri(DOCUMENT, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string document = await reader.GetStringAsync(new Uri(DOCUMENT, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(System.Net.HttpStatusCode.Unauthorized, refused.StatusCode);
		Assert.DoesNotContain("/ack/", document, StringComparison.Ordinal);
		Assert.Contains("/opsrotaplus/v1/alerts", document, StringComparison.Ordinal);
	}

	/// <summary>One line per operation, sorted, so that a reordering makes no difference.</summary>
	internal static async Task<string> DescribeContractAsync()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(false);
		using HttpClient client = host.Client("alice", OpsRotaPlusApiPolicyNames.READ);
		string json = await client.GetStringAsync(new Uri(DOCUMENT, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
		using JsonDocument document = JsonDocument.Parse(json);
		List<string> lines = [];

		foreach (JsonProperty path in document.RootElement.GetProperty("paths").EnumerateObject())
		{
			foreach (JsonProperty operation in path.Value.EnumerateObject().Where(static operation => operation.Value.ValueKind == JsonValueKind.Object))
			{
				string operationId = operation.Value.TryGetProperty("operationId", out JsonElement id) ? id.GetString()! : "<none>";
				string codes = string.Join(',', operation.Value.GetProperty("responses").EnumerateObject().Select(static r => r.Name).Order(StringComparer.Ordinal));
				lines.Add(string.Create(CultureInfo.InvariantCulture, $"{operation.Name.ToUpperInvariant(),-6} {path.Name} -> {operationId} [{codes}]"));
			}
		}

		lines.Sort(StringComparer.Ordinal);
		StringBuilder builder = new();
		lines.ForEach(line => builder.AppendLine(line));
		return builder.ToString().ReplaceLineEndings();
	}
}
