// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a history loads from a file, an API answer or a store, and that what cannot be trusted is refused.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHistoryTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ExportHistoryAsync_ACompletedInstance_HoldsTheRecordsOfTheStore()
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);

		Assert.Null(recorded.History.UnreadableReason);
		Assert.False(recorded.History.IsRedacted);
		Assert.Equal(recorded.InstanceId, recorded.History.InstanceId);
		Assert.Equal(recorded.ExecutionId, recorded.History.ExecutionId);
		Assert.Equal(recorded.Payloads.Count, recorded.History.EventCount);
		Assert.Equal(recorded.Payloads, Records(Save(recorded.History)));
	}

	// Every record keeps its text from the API answer through the file and back.
	[Fact]
	public async Task FromApiResponse_SeveralPages_RoundTripsEveryRecordByteForByte()
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);
		IReadOnlyList<string> entries = Entries(recorded.Payloads);

		WorkflowHistory history = WorkflowHistory.FromApiResponse(Page(entries.Take(3)), Page(entries.Skip(3)));

		Assert.Null(history.UnreadableReason);
		Assert.Equal(recorded.InstanceId, history.InstanceId);
		byte[] saved = Save(history);
		Assert.Equal(recorded.Payloads, Records(saved));
		using MemoryStream file = new(saved);
		WorkflowHistory loaded = WorkflowHistory.Load(file);
		Assert.Equal(saved, Save(loaded));
		Assert.Equal(recorded.ExecutionId, loaded.ExecutionId);
	}

	[Fact]
	public async Task Load_AFileWithAByteOrderMark_Loads()
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);
		using MemoryStream file = new([.. Encoding.UTF8.Preamble, .. Save(recorded.History)]);

		Assert.Null(WorkflowHistory.Load(file).UnreadableReason);
	}

	// The pages the answer was cut into have to arrive whole and in order.
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public async Task FromApiResponse_WithAPageMissing_IsUnreadable(int missing)
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);
		string[] pages = [.. Entries(recorded.Payloads).Chunk(2).Select(Page)];
		Assert.InRange(pages.Length, 3, int.MaxValue);

		WorkflowHistory history = WorkflowHistory.FromApiResponse([.. pages.Where((_, index) => index != missing)]);

		AssertRefused(history, "sequence number");
	}

	// The shape of an answer with summary=true: the payload is cut out of the record and only previewed.
	[Theory]
	[InlineData("payload")]
	[InlineData("payloadSize")]
	[InlineData("noRaw")]
	[InlineData("omitted")]
	public async Task FromApiResponse_AnAbridgedAnswer_IsUnreadable(string mark)
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);
		List<string> entries = [.. Entries(recorded.Payloads)];
		int started = entries.FindIndex(static entry => entry.Contains("\"eventType\":\"ExecutionStarted\"", StringComparison.Ordinal));
		JsonObject entry = (JsonObject)JsonNode.Parse(entries[started])!;
		JsonObject raw = (JsonObject)entry["raw"]!;
		switch (mark)
		{
			case "payload":
				string payload = raw["input"]!.GetValue<string>();
				raw.Remove("input");
				entry["payloadPreview"] = payload;
				entry["payloadSize"] = payload.Length;
				break;
			case "payloadSize":
				entry["payloadSize"] = 70000;
				break;
			case "noRaw":
				entry.Remove("raw");
				break;
			default:
				raw["tags"] = new JsonObject { ["team"] = "sales", ["$omitted"] = 12 };
				break;
		}

		entries[started] = entry.ToJsonString();

		AssertRefused(WorkflowHistory.FromApiResponse(Page(entries)), "summary=true");
	}

	[Theory]
	[InlineData("not json", "not valid JSON")]
	[InlineData("{\"items\":[]}", "JSON array")]
	[InlineData("[1]", "not an object")]
	[InlineData("[{\"raw\":{}}]", "sequence number")]
	[InlineData("[]", "no start of an execution")]
	[InlineData("[{\"sequenceNumber\":0,\"raw\":{\"eventType\":\"Surprise-Ada\",\"eventId\":1}}]", "not a history event")]
	[InlineData("[{\"sequenceNumber\":0,\"raw\":{\"eventType\":7}}]", "not a history event")]
	public void FromApiResponse_WhatIsNotAHistory_IsUnreadable(string answer, string reason)
		=> AssertRefused(WorkflowHistory.FromApiResponse(answer), reason);

	[Theory]
	[InlineData("[]", "not a workflow history file")]
	[InlineData("{\"format\":\"other\",\"formatVersion\":1,\"events\":[]}", "not a workflow history file")]
	[InlineData("{\"format\":\"goldbull.workflow.history\",\"formatVersion\":2,\"events\":[]}", "format version")]
	[InlineData("{\"format\":\"goldbull.workflow.history\",\"formatVersion\":1}", "no list of events")]
	[InlineData("{\"format\":\"goldbull.workflow.history\",\"formatVersion\":1,\"events\":[1]}", "not a history event")]
	[InlineData("{\"format\":\"goldbull.workflow.history\",\"formatVersion\":1,\"events\":[{\"eventType\":\"Surprise-Ada\"}]}", "not a history event")]
	[InlineData("{\"format\":\"goldbull.workflow.history\",\"formatVersion\":1,\"events\":[]}", "no start of an execution")]
	public void Load_WhatIsNotAHistoryFile_IsUnreadable(string content, string reason)
	{
		using MemoryStream file = new(Encoding.UTF8.GetBytes(content));

		AssertRefused(WorkflowHistory.Load(file), reason);
	}

	[Fact]
	public async Task Load_AFileCutShort_IsUnreadable()
	{
		Recorded recorded = await RecordAsync().ConfigureAwait(true);
		byte[] saved = Save(recorded.History);
		using MemoryStream file = new(saved[..(saved.Length / 2)]);

		AssertRefused(WorkflowHistory.Load(file), "cut short");
	}

	[Fact]
	public void Load_AFileAboveTheSizeLimit_IsUnreadableWithoutBeingReadToTheEnd()
	{
		using EndlessStream file = new();

		AssertRefused(WorkflowHistory.Load(file), "larger than 64 MiB");
		Assert.InRange(file.Position, WorkflowHistory.MAX_BYTES, WorkflowHistory.MAX_BYTES + (1024 * 1024));
	}

	[Fact]
	public void FromApiResponse_PagesAboveTheSizeLimit_AreUnreadable()
	{
		string half = new(' ', (int)(WorkflowHistory.MAX_BYTES / 2) + 1);

		AssertRefused(WorkflowHistory.FromApiResponse(half, half), "larger than 64 MiB");
	}

	[Fact]
	public void Load_MoreEventsThanTheLimit_IsUnreadable()
	{
		string events = string.Join(',', Enumerable.Repeat("{}", WorkflowHistory.MAX_EVENTS + 1));
		using MemoryStream file = new(Encoding.UTF8.GetBytes($"{{\"format\":\"goldbull.workflow.history\",\"formatVersion\":1,\"events\":[{events}]}}"));

		AssertRefused(WorkflowHistory.Load(file), "more than 100000 events");
	}

	[Fact]
	public void Save_AnUnreadableHistory_Throws()
	{
		using MemoryStream target = new();

		Assert.Throws<InvalidOperationException>(() => WorkflowHistory.FromApiResponse("[]").Save(target));
	}

	[Fact]
	public async Task ExportHistoryAsync_AnInstanceThatDoesNotExist_Throws()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(TestWorkflows.Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.ExportHistoryAsync("missing", Ct)).ConfigureAwait(true);
		}
	}

	private static void AssertRefused(WorkflowHistory history, string reason)
	{
		Assert.Contains(reason, history.UnreadableReason, StringComparison.Ordinal);
		Assert.Equal(0, history.EventCount);

		// A reason never repeats what the refused input holds.
		Assert.DoesNotContain("Ada", history.UnreadableReason, StringComparison.Ordinal);
	}

	private static async Task<Recorded> RecordAsync()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(TestWorkflows.Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Greeting", "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			WorkflowHistory history = await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			IWorkflowStore store = (IWorkflowStore)environment.Services.GetService(typeof(IWorkflowStore))!;
			IReadOnlyList<WorkflowHistoryEnvelope> records = await store.GetHistoryEventsAsync(instance.InstanceId, state.Instance.ExecutionId!, Ct).ConfigureAwait(true);
			return new Recorded(history, instance.InstanceId, state.Instance.ExecutionId!, [.. records.Select(static record => record.Payload)]);
		}
	}

	private static byte[] Save(WorkflowHistory history)
	{
		using MemoryStream target = new();
		history.Save(target);
		return target.ToArray();
	}

	private static IReadOnlyList<string> Records(byte[] file)
	{
		using JsonDocument document = JsonDocument.Parse(file);
		Assert.Equal("goldbull.workflow.history", document.RootElement.GetProperty("format").GetString());
		Assert.Equal(1, document.RootElement.GetProperty("formatVersion").GetInt32());
		return [.. document.RootElement.GetProperty("events").EnumerateArray().Select(static record => record.GetRawText())];
	}

	// The members the history route answers with, around the stored record.
	private static IReadOnlyList<string> Entries(IReadOnlyList<string> payloads)
		=> [.. payloads.Select(static (payload, index) =>
		{
			using JsonDocument record = JsonDocument.Parse(payload);
			string eventType = record.RootElement.GetProperty("eventType").GetString()!;
			return string.Create(CultureInfo.InvariantCulture, $"{{\"sequenceNumber\":{index},\"eventType\":\"{eventType}\",\"raw\":{payload}}}");
		})];

	private static string Page(IEnumerable<string> entries) => $"[{string.Join(',', entries)}]";

	private sealed record Recorded(WorkflowHistory History, string InstanceId, string ExecutionId, IReadOnlyList<string> Payloads);

	// Blank space without an end, as a file that is far too large looks to its reader.
	private sealed class EndlessStream : Stream
	{
		private long _position;

		public override bool CanRead => true;

		public override bool CanSeek => false;

		public override bool CanWrite => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => _position;
			set => throw new NotSupportedException();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			Array.Fill(buffer, (byte)' ', offset, count);
			_position += count;
			return count;
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
