// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Evidence;
using GoldBull.LogMgmt.Samples.Database;

namespace GoldBull.LogMgmt.TamperEvidence;

/// <summary>Verification before and after a stored entry is altered.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TamperEvidenceTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Category", "Docker")]
	public async Task AnAlteredRowIsReportedAgainstTheSignedCheckpoints()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);

		TamperReport report = await TamperDemo.RunAsync(["--Sample:PostgreSql:ConnectionString="], output, Token);

		Assert.True(report.Before.PublishedCompared);
		Assert.Empty(report.Before.Findings);
		Assert.True(report.After.IsAltered);
		Assert.Equal(LogVerificationOutcome.RowsAltered, Assert.Single(report.After.Findings).Outcome);
		Assert.Contains("After the change: ALTERED", output.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AGivenDatabaseIsNotTouchedWithoutTheWordToTamper()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		SampleStartupException refusal = await Assert.ThrowsAsync<SampleStartupException>(() => TamperDemo.RunAsync(
			["--Sample:PostgreSql:ConnectionString=Host=127.0.0.1;Port=1;Database=none;Username=none"], output, Token));

		Assert.Contains("Sample:AllowTamper", refusal.Message, StringComparison.Ordinal);
	}
}
