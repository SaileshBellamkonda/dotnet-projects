// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// What every format writes. The tests do not fix member names, columns or headings: they read the output as its format says and look for the values of each
/// section, so that no format can leave a part of the report out. What untrusted text may not do to a format is in the Escaping part of this class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LifecycleReportWriterTests
{
	private const string JSON = "json";

	private const string CSV = "csv";

	private const string MARKDOWN = "markdown";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_EverySection_IsWritten(string format)
	{
		List<string> values = Values(format, await WriteAsync(format, SampleReports.Full()));

		Assert.All(SampleReports.FullValues, expected => Assert.Contains(values, value => value.Contains(expected, StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_StaleListing_ShowsInTheOutput(string format)
	{
		string stale = await WriteAsync(format, SampleReports.Full());

		string fresh = await WriteAsync(format, SampleReports.Full() with { IsStale = false });

		Assert.NotEqual(fresh, stale);
	}

	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_EmptyReport_IsWritten(string format)
	{
		List<string> values = Values(format, await WriteAsync(format, SampleReports.Empty()));

		Assert.Contains(values, value => value.Contains("2026-06-15", StringComparison.Ordinal));
		Assert.Contains(values, value => value.Contains("inventory-main", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_CancelledToken_Throws(string format)
	{
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();
		using MemoryStream stream = new();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Writer(format)(SampleReports.Full(), stream, cancelled.Token));
	}

	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_NullArgument_Throws(string format)
	{
		using MemoryStream stream = new();

		await Assert.ThrowsAsync<ArgumentNullException>(() => Writer(format)(null!, stream, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => Writer(format)(SampleReports.Empty(), null!, Ct));
	}

	/// <summary>A caller that keeps the task and awaits it later gets every failure from the task, not from the call.</summary>
	[Theory]
	[InlineData(JSON)]
	[InlineData(CSV)]
	[InlineData(MARKDOWN)]
	public async Task WriteAsync_Failure_BelongsToTheTask(string format)
	{
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();
		using MemoryStream stream = new();

		await AssertFailsInItsTaskAsync<ArgumentNullException>(() => Writer(format)(null!, stream, Ct));
		await AssertFailsInItsTaskAsync<ArgumentNullException>(() => Writer(format)(SampleReports.Empty(), null!, Ct));
		await AssertFailsInItsTaskAsync<OperationCanceledException>(() => Writer(format)(SampleReports.Empty(), stream, cancelled.Token));
	}

	// ThrowsAsync alone accepts a call that throws before it returns, so the call stands on its own line.
	private static async Task AssertFailsInItsTaskAsync<TException>(Func<Task> call)
		where TException : Exception
	{
		Task task = call();

		await Assert.ThrowsAnyAsync<TException>(() => task);
	}

	private static Func<LifecycleReport, Stream, CancellationToken, Task> Writer(string format) => format switch
	{
		JSON => LifecycleReportWriter.WriteJsonAsync,
		CSV => LifecycleReportWriter.WriteCsvAsync,
		MARKDOWN => LifecycleReportWriter.WriteMarkdownAsync,
		_ => throw new ArgumentOutOfRangeException(nameof(format)),
	};

	private static async Task<string> WriteAsync(string format, LifecycleReport report)
	{
		using MemoryStream stream = new();

		await Writer(format)(report, stream, Ct);

		Assert.True(stream.CanWrite, "The writer closed the stream of the caller.");
		string text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(stream.ToArray());
		return format == JSON ? text : text.TrimStart('\uFEFF');
	}

	// The values of a JSON document, the cells of a CSV file, or the whole Markdown text.
	private static List<string> Values(string format, string output)
	{
		if (format == CSV)
		{
			return CsvCells.Read(output);
		}

		if (format == MARKDOWN)
		{
			return [output];
		}

		using JsonDocument document = JsonDocument.Parse(output);
		List<string> values = [];
		Collect(document.RootElement, values);
		return values;
	}

	private static void Collect(JsonElement element, List<string> values)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				foreach (JsonProperty property in element.EnumerateObject())
				{
					Collect(property.Value, values);
				}

				break;
			case JsonValueKind.Array:
				foreach (JsonElement item in element.EnumerateArray())
				{
					Collect(item, values);
				}

				break;
			case JsonValueKind.String:
				values.Add(element.GetString()!);
				break;
			case JsonValueKind.Number:
				values.Add(element.GetRawText());
				break;
			default:
				break;
		}
	}
}
