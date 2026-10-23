// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="DriverContractScenarios"/>: derive a test class in the test project of a driver, supply its harness, and every scenario of the driver contract runs against that driver as a
/// test of the same name.
/// </summary>
/// <remarks>
/// A scenario that needs data the harness does not have (prompt samples, a scripted device) is reported as skipped with the reason. The suite describes one platform: a test project that ships several drivers
/// derives one class for each, or enumerates its platforms in a theory and calls <see cref="DriverContractScenarios.Find"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class DriverContractTests
{
	/// <summary>Creates the harness of the driver under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<IDriverContractHarness> CreateHarnessAsync();

	/// <summary>PlatformDescriptor.Validate: a descriptor that a driver is built on has no violation, so the registry can create the driver.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Descriptor_Validated_ReportsNoViolation() => RunAsync(nameof(Descriptor_Validated_ReportsNoViolation));

	/// <summary>The registry holds the name and every alias of the platform as a key, and no other key stands for the platform: a key names a platform and no protocol.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases() => RunAsync(nameof(Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases));

	/// <summary>A platform that can be recognized carries at least one detection signature, the generic platform carries none, and every pattern compiles with a priority in range.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric() => RunAsync(nameof(Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric));

	/// <summary>The platform extensions of the descriptor, and those attached to the platform in the registry, pass their own checks and are exactly the keys the harness declares.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Extensions_OfThePlatform_AreValidAndDeclared() => RunAsync(nameof(Extensions_OfThePlatform_AreValidAndDeclared));

	/// <summary>The file-transfer command set that the descriptor names is held by the registry, or the platform declares that it cannot transfer files and names none.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task FileTransfer_OfThePlatform_NamesACommandSetOfTheRegistryOrNone() => RunAsync(nameof(FileTransfer_OfThePlatform_NamesACommandSetOfTheRegistryOrNone));

	/// <summary>The template platforms of each device type start with the template platform of the driver, are free of duplicates, and reach templates unless the platform declares none.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Templates_OfThePlatform_ResolveOrAreDeclaredAbsent() => RunAsync(nameof(Templates_OfThePlatform_ResolveOrAreDeclaredAbsent));

	/// <summary>The prompt rules of the descriptor recognize every prompt sample, read the mode the sample states, and take none of the other samples for a prompt.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Prompt_OfThePlatform_ReadsTheSamplesOfTheDevice() => RunAsync(nameof(Prompt_OfThePlatform_ReadsTheSamplesOfTheDevice));

	/// <summary>A session opened over a protocol of any name is accepted by every key of the platform when the descriptor lists the login style of the protocol, and refused when it does not.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Protocols_OfAnyName_AreAcceptedByTheLoginStylesOfTheDescription() => RunAsync(nameof(Protocols_OfAnyName_AreAcceptedByTheLoginStylesOfTheDescription));

	/// <summary>Opening a session, running the first command, entering and leaving the configuration mode and closing the session each cost no more fake time than the budget the harness states.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Setup_OnTheFakeClock_StaysWithinTheExpectedBudget() => RunAsync(nameof(Setup_OnTheFakeClock_StaysWithinTheExpectedBudget));

	private async Task RunAsync(string name)
	{
		ContractScenario<IDriverContractHarness> scenario = DriverContractScenarios.Find(name);
		await using IDriverContractHarness harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
