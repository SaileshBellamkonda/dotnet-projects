// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IDeviceInventorySource"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the source side of the inventory seam as <see cref="IDeviceInventorySource"/> documents it: the name is inside the grammar of names; a listing holds the entries of the source in its order, with names that are
/// unique ignoring case, each of which converts to a device target; a listing is the same every time while nothing changed, and callers that list at the same time each get the whole listing; a token that is already cancelled
/// ends the listing with a cancellation; and a source that cannot list reports it from the enumeration, before the first entry, with a message that names no device, no address and no path.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class DeviceInventorySourceContractScenarios
{
	private const int CALLERS = 8;

	/// <summary>Lists the scenarios of the inventory source contract.</summary>
	/// <value>The scenarios, in the order of the contract: the name, the listing, a second listing, concurrency, cancellation, a source that cannot list.</value>
	public static IReadOnlyList<ContractScenario<IDeviceInventorySourceContractHarness>> All { get; } =
	[
		new("Name_OfTheSource_IsInsideTheGrammarOfNames", "The name of a source is one to 64 letters, digits, dots, hyphens and underscores, and it is the same every time it is read, because the registry reads it to tell sources apart.", NameAsync),
		new("ListAsync_OfTheSource_GivesTheEntriesInTheOrderOfTheSource", "A listing holds the entries of the source in the order of the source, the name of an entry is unique within the listing ignoring case, and every entry converts to a device target.", ListsAsync),
		new("ListAsync_Twice_GivesTheSameListing", "A listing is a snapshot taken when the enumeration starts, so a second enumeration of an unchanged source gives the same entries in the same order.", TwiceAsync),
		new("ListAsync_FromSeveralCallersAtOnce_GivesEachTheWholeListing", "A source is a singleton, so callers that list at the same time each get the whole listing, in order, and none gets part of the entries of another.", ConcurrentAsync),
		new("ListAsync_WithACancelledToken_EndsWithACancellation", "A listing started with a token that is already cancelled ends with an OperationCanceledException and does not hand over the whole inventory as if nothing had happened.", CancelledAsync),
		new("ListAsync_WhenTheSourceCannotList_FailsFromTheEnumerationBeforeTheFirstEntry", "A source that cannot give a consistent list does not throw when ListAsync is called but when the enumeration starts, before the first entry, so a consumer never holds a partial inventory that looks complete, and the message of the exception names no device, no address and no path.", FailingAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IDeviceInventorySourceContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IDeviceInventorySourceContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no inventory source contract scenario named '{name}'.", nameof(name));
	}

	private static Task NameAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		string? name = harness.Source.Name;
		ContractCheck.True(SeamContractSupport.IsSourceName(name), $"The name {ContractCheck.Describe(name)} is not a name of a source: one to 64 letters, digits, dots, hyphens and underscores.");
		for (int read = 0; read < 4; read++)
		{
			ContractCheck.Equal(name, harness.Source.Name, "the name of the source on a later read");
		}

		return Task.CompletedTask;
	}

	private static async Task ListsAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Entries.Count > 0, "The harness lists no entry that the source lists.");

		IReadOnlyList<DeviceInventoryEntry> listed = await ListAllAsync(harness.Source, cancellationToken).ConfigureAwait(false);
		AssertListing(harness.Entries, listed, "the listing of the source");

		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		foreach (DeviceInventoryEntry entry in listed)
		{
			ContractCheck.True(names.Add(entry.Name), $"The name {ContractCheck.Describe(entry.Name)} is listed more than once, ignoring case: the name of an entry is unique within one listing.");
			try
			{
				_ = entry.ToTarget();
			}
			catch (InvalidOperationException)
			{
				throw ContractCheck.Fail($"The entry {ContractCheck.Describe(entry.Name)} does not convert to a device target: a source lists entries that convert.");
			}
		}
	}

	private static async Task TwiceAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Entries.Count > 0, "The harness lists no entry that the source lists.");

		IReadOnlyList<DeviceInventoryEntry> first = await ListAllAsync(harness.Source, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<DeviceInventoryEntry> second = await ListAllAsync(harness.Source, cancellationToken).ConfigureAwait(false);
		AssertListing(first, second, "the second listing of the source");
		AssertListing(harness.Entries, second, "the second listing of the source");
	}

	private static async Task ConcurrentAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Entries.Count > 0, "The harness lists no entry that the source lists.");

		List<Func<Task>> callers = [];
		for (int caller = 0; caller < CALLERS; caller++)
		{
			int number = caller + 1;
			callers.Add(async () => AssertListing(harness.Entries, await ListAllAsync(harness.Source, CancellationToken.None).ConfigureAwait(false), $"the listing of concurrent caller {number}"));
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent listings from several callers", cancellationToken).ConfigureAwait(false);
	}

	private static async Task CancelledAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Entries.Count > 0, "The harness lists no entry that the source lists.");

		List<DeviceInventoryEntry> handedOver = [];
		try
		{
			await foreach (DeviceInventoryEntry entry in harness.Source.ListAsync(SeamContractSupport.Cancelled).ConfigureAwait(false))
			{
				handedOver.Add(entry);
			}
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"ListAsync with a cancelled token threw {ex.GetType().Name}, but it must end with an OperationCanceledException.");
		}

		throw ContractCheck.Fail($"ListAsync with a cancelled token handed over {handedOver.Count} entr{(handedOver.Count == 1 ? "y" : "ies")} and ended without a cancellation; a source observes the token while it waits and between entries.");
	}

	private static async Task FailingAsync(IDeviceInventorySourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanFail, "The harness cannot make the source fail to list.");

		IDeviceInventorySource source = await harness.CreateSourceThatCannotListAsync(cancellationToken).ConfigureAwait(false);
		IAsyncEnumerable<DeviceInventoryEntry> listing;
		try
		{
			listing = source.ListAsync(cancellationToken);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"ListAsync of a source that cannot list threw {ex.GetType().Name} from the call; a failure is reported from the enumeration, so a consumer finds it where it reads the entries.");
		}

		int handedOver = 0;
		Exception? failure = null;
		try
		{
			await foreach (DeviceInventoryEntry unused in listing.WithCancellation(cancellationToken).ConfigureAwait(false))
			{
				handedOver++;
			}
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			failure = ex;
		}

		ContractCheck.True(failure is not null, $"The enumeration of a source that cannot list ended after {handedOver} entr{(handedOver == 1 ? "y" : "ies")} without a failure: a source that cannot give a consistent list reports it.");
		ContractCheck.True(handedOver == 0, $"The source handed over {handedOver} entr{(handedOver == 1 ? "y" : "ies")} before it failed: a consumer must never hold a partial inventory that looks complete, so the failure comes before the first entry.");
		for (Exception? current = failure; current is not null; current = current.InnerException)
		{
			foreach (string text in harness.Sensitive)
			{
				ContractCheck.False(current.Message.Contains(text, StringComparison.OrdinalIgnoreCase), $"The {current.GetType().Name} that the source threw holds a name, an address or a path of the inventory in its message; the text of an exception reaches logs.");
			}
		}
	}

	private static async Task<IReadOnlyList<DeviceInventoryEntry>> ListAllAsync(IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		List<DeviceInventoryEntry> entries = [];
		try
		{
			await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken).WithCancellation(cancellationToken).ConfigureAwait(false))
			{
				entries.Add(entry);
			}
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"ListAsync threw {ex.GetType().Name} for a source that the harness lists with {entries.Count} entr{(entries.Count == 1 ? "y" : "ies")}; a source that can list does not fail.");
		}

		return entries;
	}

	private static void AssertListing(IReadOnlyList<DeviceInventoryEntry> expected, IReadOnlyList<DeviceInventoryEntry> actual, string subject)
	{
		ContractCheck.Equal(expected.Count, actual.Count, $"the number of entries in {subject}");
		for (int index = 0; index < expected.Count; index++)
		{
			ContractCheck.True(expected[index].Equals(actual[index]), $"The entry number {index + 1} of {subject} is {ContractCheck.Describe(actual[index].Name)}, which is not the entry {ContractCheck.Describe(expected[index].Name)} that the source lists there, or differs from it in a member: a listing holds the entries in the order of the source.");
		}
	}
}
