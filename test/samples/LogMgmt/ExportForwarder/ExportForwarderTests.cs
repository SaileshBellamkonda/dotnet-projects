// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.ExportForwarder;

/// <summary>What the export brings to the collector.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExportForwarderTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Category", "Docker")]
	public async Task EveryEntryReachesTheCollector_WithoutWhatTheCallerMayNotRead()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);

		IReadOnlyCollection<CollectedRecord> records = await Forwarder.RunAsync(["--Sample:PostgreSql:ConnectionString="], output, Token);

		Assert.Equal(["Order 1001 placed", "Order 1002 failed", "Payment 7 accepted"], records.Select(static record => record.Body).Order(StringComparer.Ordinal));
		Assert.All(records, static record => Assert.True(Guid.TryParse(record.Attributes["log.record.uid"], out _)));
		Assert.All(records, static record => Assert.DoesNotContain("exception.stacktrace", record.Attributes.Keys));
		CollectedRecord payment = records.Single(static record => record.Body == "Payment 7 accepted");
		Assert.NotEqual("4111111111111111", payment.Attributes["cardNumber"]);
		Assert.Contains("The collector received 3 records", output.ToString(), StringComparison.Ordinal);
	}
}
