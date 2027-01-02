// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The registration: the marks, the guarded type and the options that are refused at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapRegistrationTests
{
	[Fact]
	public async Task TheSteps_AreMarked()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddLdapSteps(), expectations: null, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Theory]
	[InlineData(null, "Ldap/Search", true)]
	[InlineData(null, "Http/Send", false)]
	[InlineData("hr", "hr/Ldap/Search", true)]
	[InlineData("hr", "Ldap/Search", false)]
	public async Task TheConnectionType_IsGuarded(string? key, string step, bool allowed)
	{
		using LdapStepsHost host = new(serviceKey: key);

		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>().GetAsync("dir", TestContext.Current.CancellationToken))!;

		Assert.Equal(allowed, connection.AllowsStep(step));
	}

	[Theory]
	[InlineData("base")]
	[InlineData("group")]
	[InlineData("operation")]
	[InlineData("results")]
	[InlineData("timeout")]
	[InlineData("certificates")]
	public void OptionsThatCannotBeUsed_FailTheStart(string problem)
	{
		using LdapStepsHost host = new(options =>
		{
			switch (problem)
			{
				case "base": options.AllowedBaseDns.Add("people"); break;
				case "group": options.AllowedGroupDns.Add("cn=a,"); break;
				case "operation": options.AllowedWriteOperations.Add("Delete"); break;
				case "results": options.MaxResults = 1001; break;
				case "timeout": options.Timeout = TimeSpan.Zero; break;
				default: options.TrustedCertificateDirectory = "certs"; break;
			}
		});

		_ = Assert.Throws<OptionsValidationException>(() => host.Services.GetRequiredService<IOptionsMonitor<LdapStepOptions>>().CurrentValue);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheStartCheckFails()
	{
		ServiceCollection services = [];
		_ = services.AddWorkflowWorker(static builder => builder.AddLdapSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}
}
