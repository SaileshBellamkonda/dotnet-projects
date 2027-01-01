// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// Keeps the written report in the shape of the sample that the tests of the report reader read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReportFormatTests
{
	[Fact]
	public async Task RunAsync_FailedReport_HasTheShapeOfTheSharedSample()
	{
		JsonObject sample = await ReadAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "failed.coyote-report.json"));
		string directory = Directory.CreateTempSubdirectory("report-format-").FullName;
		try
		{
			ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
				async () =>
				{
					int counter = 0;
					async Task IncrementAsync()
					{
						int read = counter;
						await Task.Yield();
						counter = read + 1;
					}

					await Task.WhenAll(IncrementAsync(), IncrementAsync()).ConfigureAwait(true);
					if (counter != 2)
					{
						throw new InvalidOperationException("lost update");
					}
				},
				new ConcurrencyTestOptions
				{
					Iterations = 100,
					Seed = 1,
					TestName = (string?)sample["testName"],
					ReportDirectory = directory,
				},
				TestContext.Current.CancellationToken);

			Assert.NotNull(result.ReportPath);
			Assert.EndsWith(".coyote-report.json", result.ReportPath, StringComparison.Ordinal);
			JsonObject written = await ReadAsync(result.ReportPath);

			// Paths, counts and bug texts differ between runs; the names, their order and the kinds of value must not.
			Assert.Equal(
				sample.Select(property => (property.Key, property.Value?.GetValueKind())),
				written.Select(property => (property.Key, property.Value?.GetValueKind())));
			foreach (string name in (string[])["version", "testName", "verdict", "seed", "replayed"])
			{
				Assert.True(JsonNode.DeepEquals(sample[name], written[name]), name);
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static async Task<JsonObject> ReadAsync(string path)
		=> JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true))!.AsObject();
}
