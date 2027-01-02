// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Samples.Database;

namespace GoldBull.LogMgmt.RetentionAndHolds;

/// <summary>What the monthly retention keeps with a legal hold and drops without one.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RetentionAndHoldsTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Category", "Docker")]
	public async Task AHoldKeepsItsMonthForEveryApplication_UntilItIsReleased()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);

		RetentionReport report = await RetentionDemo.RunAsync(["--Sample:PostgreSql:ConnectionString="], output, Token);

		Assert.Equal(["Shop, three months ago", "Billing, three months ago", "Shop, this month"], report.WhileHeld);
		Assert.Equal(["Shop, this month"], report.AfterRelease);
		Assert.Contains("Dropped by retention", output.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task AGivenDatabaseIsNotTouchedWithoutTheWordToDrop()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		SampleStartupException refusal = await Assert.ThrowsAsync<SampleStartupException>(() => RetentionDemo.RunAsync(
			["--Sample:PostgreSql:ConnectionString=Host=127.0.0.1;Port=1;Database=none;Username=none"], output, Token));

		Assert.Contains("Sample:AllowDrop", refusal.Message, StringComparison.Ordinal);
	}
}
