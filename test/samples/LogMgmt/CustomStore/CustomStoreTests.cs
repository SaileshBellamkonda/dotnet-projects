// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.LogMgmt.CustomStore;

/// <summary>The file store behind the log service.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CustomStoreTests : IDisposable
{
	private const string SHOP = "11111111-2222-3333-4444-555555555555";
	private const string BILLING = "22222222-2222-3333-4444-555555555555";

	private readonly DirectoryInfo _directory = System.IO.Directory.CreateTempSubdirectory("custom-store-");

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _directory.Delete(recursive: true);

	[Fact]
	public async Task EntriesSentToTheService_AreKeptInTheFilesOfTheirApplication()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		await StoreDemo.RunAsync(_directory.FullName, output, Token);

		Assert.Equal(["Order 1001 placed", "Order 1002 failed"], await MessagesAsync(SHOP));
		Assert.Equal(["Invoice 77 is overdue"], await MessagesAsync(BILLING));
		Assert.Contains("Invoice 77 is overdue", output.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task WritesAtTheSameTime_EachKeepTheirOwnLine()
	{
		using FileLogRepository store = new(_directory.FullName);

		await Task.WhenAll(Enumerable.Range(0, 50).Select(number => store.WriteAsync(
			new LogEntry { ApplicationId = Guid.Parse(SHOP), Timestamp = DateTimeOffset.UtcNow, Level = "Information", Message = $"Entry {number:D2}" },
			Token)));

		Assert.Equal(Enumerable.Range(0, 50).Select(static number => $"Entry {number:D2}"), (await MessagesAsync(SHOP)).Order(StringComparer.Ordinal));
	}

	private async Task<IReadOnlyList<string>> MessagesAsync(string application)
	{
		List<string> messages = [];
		string folder = Path.Combine(_directory.FullName, application);
		if (System.IO.Directory.Exists(folder))
		{
			foreach (string file in System.IO.Directory.EnumerateFiles(folder, "*.jsonl").Order(StringComparer.Ordinal))
			{
				foreach (string line in await File.ReadAllLinesAsync(file, Token))
				{
					using JsonDocument entry = JsonDocument.Parse(line);
					messages.Add(entry.RootElement.GetProperty("Message").GetString()!);
				}
			}
		}

		return messages;
	}
}
