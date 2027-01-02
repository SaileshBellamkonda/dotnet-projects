// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What the verifier reports after changes that the append-only triggers otherwise refuse.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogCheckpointVerifierTests(LogMgmtPostgreSqlContainerFixture fixture) : LogEvidenceTestBase(fixture)
{
	[Fact]
	public async Task Verify_Untouched_FindsNothingAsync()
	{
		await SealedAsync();

		LogVerificationReport report = await VerifyAsync();

		Assert.Empty(report.Findings);
		Assert.Equal((false, false, false, 2), (report.IsAltered, report.IsUnproven, report.PublishedCompared, report.Checkpoints));
	}

	[Theory]
	[InlineData("UPDATE logging.logs SET message = 'other' WHERE message = 'first'", LogVerificationOutcome.RowsAltered)]
	[InlineData("UPDATE logging.logs SET properties = 'k=>w' WHERE message = 'first'", LogVerificationOutcome.RowsAltered)]
	[InlineData("DELETE FROM logging.logs WHERE message = 'first'", LogVerificationOutcome.RowsMissing)]
	[InlineData(
		"INSERT INTO logging.logs (application_id, timestamp, level, message, created_at) VALUES ('11111111-2222-3333-4444-555555555555', '2020-01-02+00', 'Error', 'backdated', '2020-01-02+00')",
		LogVerificationOutcome.RowsAdded)]
	[InlineData(
		"INSERT INTO logging.logs (application_id, timestamp, level, message, created_at) VALUES ('11111111-2222-3333-4444-555555555555', '2020-03-02+00', 'Error', 'new month', '2020-01-02+00')",
		LogVerificationOutcome.RowsAdded)]
	public async Task Verify_ChangedRows_NamesTheWindowAndTheMonthAsync(string change, LogVerificationOutcome outcome)
	{
		await SealedAsync();
		await TamperAsync(change);

		LogVerificationReport report = await VerifyAsync();

		LogVerificationFinding finding = Assert.Single(report.Findings);
		Assert.Equal((outcome, 1L), (finding.Outcome, finding.Sequence!.Value));
		Assert.True(report.IsAltered);
	}

	[Fact]
	public async Task Verify_RemovedMiddleCheckpoint_IsMissingAsync()
	{
		await SealedAsync();
		Clock.Now = Clock.Now.AddMinutes(15);
		await SealAsync();
		await TamperAsync("DELETE FROM logging.checkpoints WHERE sequence = 2");

		LogVerificationReport report = await VerifyAsync();

		Assert.Contains(report.Findings, static finding => finding is { Outcome: LogVerificationOutcome.CheckpointMissing, Sequence: 3 });
	}

	[Fact]
	public async Task Verify_ChangedCheckpoint_IsAlteredAsync()
	{
		await SealedAsync();
		await TamperAsync("UPDATE logging.checkpoints SET range_to = range_to + interval '1 second' WHERE sequence = 2");

		LogVerificationReport report = await VerifyAsync();

		Assert.Contains(report.Findings, static finding => finding is { Outcome: LogVerificationOutcome.CheckpointAltered, Sequence: 2 });
	}

	[Fact]
	public async Task Verify_RemovedNewestCheckpoints_ShowOnlyAgainstPublishedCopiesAsync()
	{
		MemoryPublisher publisher = new();
		await SealedAsync(publisher);
		await TamperAsync("DELETE FROM logging.checkpoints WHERE sequence = 2");

		LogVerificationReport without = await VerifyAsync();
		LogVerificationReport with = await VerifyAsync(publisher.Published);

		Assert.Empty(without.Findings);
		Assert.Equal((LogVerificationOutcome.PublishedMissing, 2L), (Assert.Single(with.Findings).Outcome, with.Findings[0].Sequence!.Value));
		Assert.True(with.PublishedCompared);
	}

	[Fact]
	public async Task Verify_PublishedCopyThatIsNotTheStoredOne_DiffersAsync()
	{
		await SealedAsync();
		List<LogCheckpoint> published = await ChainAsync();
		published[0] = published[0] with { To = published[0].To.AddSeconds(1) };

		LogVerificationReport report = await VerifyAsync(published);

		Assert.Equal(LogVerificationOutcome.PublishedDiffers, Assert.Single(report.Findings).Outcome);
	}

	[Fact]
	public async Task Verify_ARotatedKey_NeedsBothPublicKeysAsync()
	{
		await SealedAsync();
		using ECDsa next = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		Clock.Now = Clock.Now.AddMinutes(15);
		using (LogCheckpointService service = Service(signer: new EcdsaLogCheckpointSigner(next)))
		{
			await service.RunOnceAsync(Token);
		}

		LogVerificationReport both = await VerifyAsync(null, PublicKey, next.ExportSubjectPublicKeyInfoPem());
		LogVerificationReport one = await VerifyAsync(null, PublicKey);

		Assert.Empty(both.Findings);
		Assert.Equal((LogVerificationOutcome.UnknownKey, 3L), (Assert.Single(one.Findings).Outcome, one.Findings[0].Sequence!.Value));
		Assert.Equal((false, true), (one.IsAltered, one.IsUnproven));
	}

	[Fact]
	public async Task Verify_AMonthDroppedByHand_IsMissingAsync()
	{
		await SealedAsync();
		await RunAsync("DROP TABLE logging.logs_2020_01");

		LogVerificationReport report = await VerifyAsync();

		LogVerificationFinding finding = Assert.Single(report.Findings);
		Assert.Equal((LogVerificationOutcome.MonthMissing, "logs_2020_01"), (finding.Outcome, finding.Partition));
	}

	[Fact]
	public async Task Verify_AMonthDroppedWithoutARecord_IsRetiredWithoutFullCoverageAndNamesExportsAsync()
	{
		await SealedAsync();
		await RunAsync("INSERT INTO logging.exports (destination, received_from, received_to, entry_count, actor) VALUES ('siem', '2020-01-01+00', '2020-01-02+00', 1, 'a')");
		await RunAsync("DROP TABLE logging.logs_2020_01; SELECT logging.fn_record_partition_history('logs_2020_01', 'Dropped', 'retention')");

		LogVerificationReport report = await VerifyAsync();

		LogVerificationFinding finding = Assert.Single(report.Findings);
		Assert.Equal(LogVerificationOutcome.RetiredWithoutFullCoverage, finding.Outcome);
		Assert.StartsWith("siem: 2020-01-01T00:00:00Z", Assert.Single(finding.Exports), StringComparison.Ordinal);
		Assert.Equal((false, true), (report.IsAltered, report.IsUnproven));
	}

	// A drop that the history claims but that did not happen must not hide a change.
	[Theory]
	[InlineData("UPDATE logging.logs SET message = 'other' WHERE message = 'first'", LogVerificationOutcome.RowsAltered)]
	[InlineData("DELETE FROM logging.logs WHERE message = 'first'", LogVerificationOutcome.RowsMissing)]
	public async Task Verify_AForgedDrop_DoesNotHideChangedRowsAsync(string change, LogVerificationOutcome outcome)
	{
		await SealedAsync();
		await RunAsync("SELECT logging.fn_record_partition_history('logs_2020_01', 'Dropped', 'retention')");
		await TamperAsync(change);

		LogVerificationReport report = await VerifyAsync();

		Assert.Contains(report.Findings, finding => finding.Outcome == outcome && finding.Partition == "logs_2020_01");
		Assert.True(report.IsAltered);
	}

	[Fact]
	public async Task Verify_ADetachedMonth_IsStillComparedAsync()
	{
		await SealedAsync();
		await RunAsync("ALTER TABLE logging.logs DETACH PARTITION logging.logs_2020_01");

		Assert.Empty((await VerifyAsync()).Findings);
	}

	// Two checkpoints: rows of January and February in the first, an empty second window.
	private async Task SealedAsync(ILogCheckpointPublisher? publisher = null)
	{
		await InsertAsync("01", "2020-01-20+00", "first").ConfigureAwait(true);
		await InsertAsync("02", "2020-02-20+00", "second").ConfigureAwait(true);
		await SealAsync(publisher).ConfigureAwait(true);
		Clock.Now = Clock.Now.AddMinutes(15);
		await SealAsync(publisher).ConfigureAwait(true);
	}
}
