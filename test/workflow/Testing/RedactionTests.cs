// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that saving a history masks the values of secret properties, wherever a payload holds them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RedactionTests
{
	// Every value that must not survive a save holds this.
	private const string SECRET = "zq7secret";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Save_ByDefault_MasksSecretsAtAnyDepthAndInAnyCase()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);

		string saved = Save(history);

		Assert.DoesNotContain(SECRET, saved, StringComparison.Ordinal);

		// What is not a secret stays, and the file says that values were masked.
		Assert.Contains("Ada", saved, StringComparison.Ordinal);
		Assert.Contains("visible", saved, StringComparison.Ordinal);
		using JsonDocument file = JsonDocument.Parse(saved);
		Assert.True(file.RootElement.GetProperty("redacted").GetBoolean());
	}

	[Fact]
	public async Task Save_WithRedactionOff_KeepsEveryValue()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);

		string saved = Save(history, new WorkflowHistorySaveOptions { Redact = false });

		Assert.Contains(SECRET, saved, StringComparison.Ordinal);
		using JsonDocument file = JsonDocument.Parse(saved);
		Assert.False(file.RootElement.GetProperty("redacted").GetBoolean());
	}

	[Fact]
	public async Task Save_WithAFurtherName_MasksThatTooAndOnlyWhatIsListed()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);
		WorkflowHistorySaveOptions options = new();
		options.SecretPropertyNames.Add("NOTE");
		options.SecretPropertyNames.Remove("password");

		string saved = Save(history, options);

		Assert.DoesNotContain("visible", saved, StringComparison.Ordinal);
		Assert.Contains($"{SECRET}-password", saved, StringComparison.Ordinal);
		Assert.DoesNotContain($"{SECRET}-token", saved, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Save_AHistoryWithoutSecrets_LeavesItsRecordsAsTheyWere()
	{
		WorkflowHistory history = await RecordAsync(new Person { Name = "Ada" }).ConfigureAwait(true);

		string saved = Save(history);

		Assert.Equal(Save(history, new WorkflowHistorySaveOptions { Redact = false }), saved);
	}

	// A masked value keeps its JSON type, so that the workflow can still read its input.
	[Fact]
	public async Task Replay_OfARedactedFile_SaysSoAndStillReadsThePayloads()
	{
		WorkflowHistory history = await RecordAsync().ConfigureAwait(true);
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(Save(history)));
		WorkflowHistory loaded = WorkflowHistory.Load(stream);

		WorkflowReplayResult result = new WorkflowReplayer(TestWorkflows.Register).Replay(loaded);

		Assert.True(loaded.IsRedacted);
		Assert.Equal(WorkflowReplayOutcome.Replayed, result.Outcome);
		Assert.True(result.UsedRedactedHistory);

		// Saving it again keeps the mark, whatever the options.
		using JsonDocument again = JsonDocument.Parse(Save(loaded, new WorkflowHistorySaveOptions { Redact = false }));
		Assert.True(again.RootElement.GetProperty("redacted").GetBoolean());
	}

	private static Task<WorkflowHistory> RecordAsync()
		=> RecordAsync(new Person
		{
			Name = "Ada",
			AdditionalData = new Dictionary<string, object>
			{
				["note"] = "visible",
				["PassWord"] = $"{SECRET}-password",
				["nested"] = new { Token = $"{SECRET}-token", deeper = new[] { new { APIKEY = $"{SECRET}-apikey" } } },
				["secret"] = new { inside = $"{SECRET}-object" },
				["authorization"] = new[] { $"{SECRET}-list" },

				// JSON held in a string, and that once more.
				["document"] = JsonSerializer.Serialize(new { connectionString = $"{SECRET}-string", next = JsonSerializer.Serialize(new[] { new { token = $"{SECRET}-twice" } }) }),
			},
		});

	private static async Task<WorkflowHistory> RecordAsync(Person input)
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(TestWorkflows.Register, cancellationToken: Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync("Greeting", "1", input, Ct).ConfigureAwait(true);
			await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			return await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);
		}
	}

	private static string Save(WorkflowHistory history, WorkflowHistorySaveOptions? options = null)
	{
		using MemoryStream target = new();
		history.Save(target, options);
		return Encoding.UTF8.GetString(target.ToArray());
	}
}
