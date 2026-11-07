// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The command policy contract suite of NetTiller.TestKit, run against the command policy that the lists register: a package outside the core passes the same suite as the core. The suite asks with the device type <c>cisco_ios</c>, whose list denies
/// the commands of the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsPolicyContractTests
{
	/// <summary>Gets the scenarios of the command policy suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> CommandPolicyScenarios => [.. CommandPolicyContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the command policy of the lists, which the container hands out, keeps the command policy contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(CommandPolicyScenarios))]
	public async Task CommandPolicy_OfTheLists_KeepsTheContract(string scenario)
	{
		// Arrange
		await using CommandPolicyHarness harness = new();

		// Act and Assert
		try
		{
			await CommandPolicyContractScenarios.Find(scenario).RunAsync(harness, Ct);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}

	private sealed class CommandPolicyHarness : ICommandPolicyContractHarness
	{
		private readonly ServiceProvider _provider = Build();

		public CommandPolicyContractCapabilities Capabilities { get; } = new();

		public ICommandPolicy Policy => _provider.GetServices<ICommandPolicy>().Single();

		public IReadOnlyList<string> Allowed { get; } = ["show clock", "show version"];

		public IReadOnlyList<string> Denied { get; } = ["reload", "reload in 5", "write erase"];

		public async ValueTask DisposeAsync() => await _provider.DisposeAsync();

		private static ServiceProvider Build()
		{
			ServiceCollection services = new();
			_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists());
			return services.BuildServiceProvider();
		}
	}
}
