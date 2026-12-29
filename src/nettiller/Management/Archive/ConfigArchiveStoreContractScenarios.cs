// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The scenarios every <see cref="IConfigArchiveStore"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// A test project loops over <see cref="All"/> and runs each scenario against a new harness. A scenario that finds a clause broken throws
/// <see cref="ConfigArchiveStoreContractViolationException"/>.
/// </para>
/// <para>
/// The scenarios read no clock and start no timer: the capture times of their entries are fixed values. What a store does when its database or its
/// directory fails is its own to test.
/// </para>
/// </remarks>
public static partial class ConfigArchiveStoreContractScenarios
{
	/// <summary>Lists the scenarios of the archive store contract.</summary>
	/// <value>The scenarios.</value>
	public static IReadOnlyList<ConfigArchiveStoreContractScenario> All { get; } =
	[
		new("AddAsync_OfTheFirstEntry_AddsAVersionThatCanBeRead", "An added entry is a version that its id, the latest version, the list and the device list all give.", FirstEntryAsync),
		new("AddAsync_OfAnEntry_ReturnsEveryMemberAsItWasAdded", "A store neither redacts nor changes an entry, so every member comes back as it was given, line ends and characters outside ASCII included.", EveryMemberAsync),
		new("AddAsync_OfTheLatestContentAgain_AddsNoVersion", "An entry with the hash and the text of the latest version adds nothing, whatever its other members say.", SameContentAsync),
		new("AddAsync_WhenTheHashOrTheTextDiffers_AddsAVersion", "A change of the hash alone, which a changed secret gives, or of the text alone is a new version.", ChangedContentAsync),
		new("AddAsync_OfAnEarlierContentAfterAChange_AddsAVersion", "Only the latest version decides, so a configuration that returns to an earlier state is a new version.", ReturnedContentAsync),
		new("ListAsync_OfSeveralVersions_GivesTheLastAddedFirstUpToTheLimit", "Versions are ordered by when they were added, not by their capture time, and a list is a snapshot that a later add does not change.", ListOrderAsync),
		new("AddAsync_ForOtherSourcesAndDevices_KeepsSeparateHistories", "There is one history per device key and source; keys are compared ordinally and may hold any character.", SeparateHistoriesAsync),
		new("GetAsync_OfWhatWasNeverAdded_GivesNothing", "An unknown version id, device or source gives no version.", UnknownAsync),
		new("ListDevicesAsync_OfSeveralDevices_NamesEachOnceInOrdinalOrder", "The device list names every key with a version once, in ordinal order.", DeviceListAsync),
		new("AddAsync_OfATextLongerThanTheCap_IsRefusedAndStoresNothing", "A text of the cap is stored and a longer one is refused with fixed text before anything is kept.", CapAsync),
		new("Store_OfABlankDeviceKeyOrALimitBelowOne_IsRefused", "A blank device key and a limit below one are refused as arguments.", BadArgumentsAsync),
		new("Store_WithACancelledToken_EndsWithACancellationAndAddsNothing", "A call with a token that is already cancelled ends with a cancellation and changes nothing.", CancelledAsync),
		new("AddAsync_FromSeveralCallersAtOnce_AddsOneVersionOfOneContent", "A store is shared, and callers that add one content at the same time make one version of it.", ConcurrentAsync),
	];
}
