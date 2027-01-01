// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.CustomSteps;

/// <summary>Whom the sample's workflow reaches, and how.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CustomStepsTests
{
	[Fact]
	public async Task RoutineMattersAreMailed_UrgentOnesTextedAndCalledUntilSomebodyAnswers()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);
		CustomStepsReport report = await Program.RunAsync(["--Sample:PostgreSql:ConnectionString="], output, TestContext.Current.CancellationToken);

		Assert.Equal("email", report.Routine.Channel);
		Assert.Equal(Assert.Single(report.Routine.Tried), report.Routine.ReachedUserId);

		// The first call is not answered, so the other person is tried.
		Assert.Equal("phone", report.Urgent.Channel);
		Assert.Equal(2, report.Urgent.Tried.Distinct().Count());
		Assert.Equal(report.Urgent.Tried[1], report.Urgent.ReachedUserId);

		Assert.Equal("none", report.Unstaffed.Channel);
		Assert.Null(report.Unstaffed.ReachedUserId);
		Assert.Empty(report.Unstaffed.Tried);

		Assert.Equal(["email", "sms", "call", "sms", "call"], report.Contacts.Select(static contact => contact.Channel));
		Assert.NotEqual(report.Contacts[1].To, report.Contacts[3].To);
		Assert.Contains("Payments are failing: phone, 2 tried.", output.ToString(), StringComparison.Ordinal);
	}
}
