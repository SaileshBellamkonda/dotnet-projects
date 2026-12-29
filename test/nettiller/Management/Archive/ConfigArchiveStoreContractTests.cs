// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Runs <see cref="ConfigArchiveStoreContractScenarios"/> against the in-memory double, and against broken forms of it: a scenario that a broken store passes checks nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigArchiveStoreContractTests
{
	private static readonly (ConfigArchiveStoreFault Fault, string Scenario)[] _controls =
	[
		(ConfigArchiveStoreFault.ChangesTheText, "AddAsync_OfTheFirstEntry_AddsAVersionThatCanBeRead"),
		(ConfigArchiveStoreFault.NormalizesLineEnds, "AddAsync_OfAnEntry_ReturnsEveryMemberAsItWasAdded"),
		(ConfigArchiveStoreFault.AlwaysAdds, "AddAsync_OfTheLatestContentAgain_AddsNoVersion"),
		(ConfigArchiveStoreFault.ComparesTheHashOnly, "AddAsync_WhenTheHashOrTheTextDiffers_AddsAVersion"),
		(ConfigArchiveStoreFault.ComparesEveryVersion, "AddAsync_OfAnEarlierContentAfterAChange_AddsAVersion"),
		(ConfigArchiveStoreFault.ListsTheOldestFirst, "ListAsync_OfSeveralVersions_GivesTheLastAddedFirstUpToTheLimit"),
		(ConfigArchiveStoreFault.OrdersByCaptureTime, "ListAsync_OfSeveralVersions_GivesTheLastAddedFirstUpToTheLimit"),
		(ConfigArchiveStoreFault.GivesALiveList, "ListAsync_OfSeveralVersions_GivesTheLastAddedFirstUpToTheLimit"),
		(ConfigArchiveStoreFault.FoldsTheKeyCase, "AddAsync_ForOtherSourcesAndDevices_KeepsSeparateHistories"),
		(ConfigArchiveStoreFault.AnswersAnyVersionId, "GetAsync_OfWhatWasNeverAdded_GivesNothing"),
		(ConfigArchiveStoreFault.NamesADevicePerSource, "ListDevicesAsync_OfSeveralDevices_NamesEachOnceInOrdinalOrder"),
		(ConfigArchiveStoreFault.IgnoresTheCap, "AddAsync_OfATextLongerThanTheCap_IsRefusedAndStoresNothing"),
		(ConfigArchiveStoreFault.QuotesTheTextWhenItRefuses, "AddAsync_OfATextLongerThanTheCap_IsRefusedAndStoresNothing"),
		(ConfigArchiveStoreFault.AcceptsBadArguments, "Store_OfABlankDeviceKeyOrALimitBelowOne_IsRefused"),
		(ConfigArchiveStoreFault.IgnoresCancellation, "Store_WithACancelledToken_EndsWithACancellationAndAddsNothing"),
		(ConfigArchiveStoreFault.AlwaysAdds, "AddAsync_FromSeveralCallersAtOnce_AddsOneVersionOfOneContent"),
	];

	/// <summary>Gets the scenarios of the contract.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. ConfigArchiveStoreContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the broken stores.</summary>
	/// <value>For each, the number of the control, so that the fault enumeration can stay internal.</value>
	public static TheoryData<int> Controls => [.. Enumerable.Range(0, _controls.Length)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task RunAsync_OfTheTestDouble_Passes(string scenario)
	{
		// Arrange
		await using ConfigArchiveStoreHarness harness = new();

		// Act and Assert
		await ConfigArchiveStoreContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	[Theory]
	[MemberData(nameof(Controls))]
	public async Task RunAsync_OfABrokenStore_FailsAndNamesTheScenario(int control)
	{
		// Arrange
		(ConfigArchiveStoreFault fault, string scenario) = _controls[control];
		await using ConfigArchiveStoreHarness harness = new(fault);

		// Act
		ConfigArchiveStoreContractViolationException violation = await Assert.ThrowsAsync<ConfigArchiveStoreContractViolationException>(
			() => ConfigArchiveStoreContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", violation.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void All_Scenarios_HaveAUniqueNameAClauseAndABrokenStore()
	{
		// Act
		string[] names = [.. ConfigArchiveStoreContractScenarios.All.Select(static scenario => scenario.Name)];

		// Assert
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		Assert.All(ConfigArchiveStoreContractScenarios.All, static scenario => Assert.False(string.IsNullOrWhiteSpace(scenario.Clause)));
		Assert.All(ConfigArchiveStoreContractScenarios.All, static scenario => Assert.Equal(scenario.Name, scenario.ToString()));
		Assert.Empty(names.Except(_controls.Select(static control => control.Scenario), StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("no such scenario")]
	[InlineData(" ")]
	public void Find_OfAnUnknownName_IsRefused(string name)
	{
		// Act and Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => ConfigArchiveStoreContractScenarios.Find(name));
	}

	[Fact]
	public async Task RunAsync_WithoutAHarness_IsRefused()
	{
		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => ConfigArchiveStoreContractScenarios.All[0].RunAsync(null!, Ct));
	}
}
