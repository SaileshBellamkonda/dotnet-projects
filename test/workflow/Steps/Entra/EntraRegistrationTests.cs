// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The registration: the marks, the guarded type and the options that are refused at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntraRegistrationTests
{
	[Fact]
	public async Task TheSteps_AreMarked()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddEntraSteps(), expectations: null, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Theory]
	[InlineData(null, "Entra/GetUser", true)]
	[InlineData(null, "Http/Send", false)]
	[InlineData("hr", "hr/Entra/GetUser", true)]
	[InlineData("hr", "Entra/GetUser", false)]
	public async Task TheConnectionType_IsGuarded(string? key, string step, bool allowed)
	{
		using EntraStepsHost host = new(serviceKey: key);

		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>().GetAsync("graph", TestContext.Current.CancellationToken))!;

		Assert.Equal(allowed, connection.AllowsStep(step));
	}

	[Theory]
	[InlineData("domain")]
	[InlineData("group")]
	[InlineData("operation")]
	[InlineData("results")]
	public void OptionsThatCannotBeUsed_FailTheStart(string problem)
	{
		using EntraStepsHost host = new(options =>
		{
			switch (problem)
			{
				case "domain": options.AllowedUserDomains.Add("@example.com"); break;
				case "group": options.AllowedGroupIds.Add("staff"); break;
				case "operation": options.AllowedWriteOperations.Add("DeleteUser"); break;
				default: options.MaxResults = 1000; break;
			}
		});

		_ = Assert.Throws<OptionsValidationException>(() => host.Services.GetRequiredService<IOptionsMonitor<EntraStepOptions>>().CurrentValue);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheStartCheckFails()
	{
		ServiceCollection services = [];
		_ = services.AddWorkflowWorker(static builder => builder.AddEntraSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}
}
