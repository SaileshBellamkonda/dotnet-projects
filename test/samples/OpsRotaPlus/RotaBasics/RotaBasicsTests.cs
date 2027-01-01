// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.RotaBasics;

/// <summary>Who the sample finds on call, against a database it starts itself.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RotaBasicsTests
{
	[Fact]
	public async Task TheShiftsAndTheOverrideDecideWhoIsOnCall()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);
		RotaBasicsReport report = await Program.RunAsync(
			["--Sample:PostgreSql:ConnectionString="], output, TestContext.Current.CancellationToken);

		Assert.Equal(["Asha Rao", "Ben Okafor", "Chidi Eze"], report.Members);
		Assert.Equal(
			[
				"the day shift, the higher priority of two: Asha Rao",
				"Ben Okafor covers Asha Rao: Ben Okafor",
				"the override is over: Asha Rao",
				"the night shift: Chidi Eze",
				"the override cancelled: Asha Rao",
			],
			report.Answers.Select(static answer => $"{answer.Moment}: {string.Join(", ", answer.Names)}"));

		Assert.Contains("Ben Okafor covers Asha Rao", output.ToString(), StringComparison.Ordinal);
	}
}
