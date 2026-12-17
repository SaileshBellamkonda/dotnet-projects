// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IStateSource"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// The interface of a state source is its name and nothing more yet, so the scenarios check the name as <see cref="IStateSource.Name"/> documents it: it is one to 64 letters, digits, dots, hyphens and underscores, it is the
/// same every time it is read, and it is the same when it is read from several threads at once, because the registry reads it when it is created and a preference list of a platform refers to the source by it.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework. The state-source seam is experimental (diagnostic <c>GBNP0002</c>).
/// </para>
/// </remarks>
[Experimental("GBNP0002", Message = "The state-source seam is experimental: it has no state records yet and may change or be removed in a minor release.")]
public static class StateSourceContractScenarios
{
	private const int READERS = 8;

	/// <summary>Lists the scenarios of the state source contract.</summary>
	/// <value>The scenarios, in the order of the contract: the grammar of the name, the stability of the name, the name from several threads.</value>
	public static IReadOnlyList<ContractScenario<IStateSourceContractHarness>> All { get; } =
	[
		new("Name_OfTheSource_IsInsideTheGrammarOfNames", "The name of a state source is one to 64 letters, digits, dots, hyphens and underscores, so that the registry accepts the source and a preference list of a platform can refer to it.", GrammarAsync),
		new("Name_OfTheSource_IsTheSameOnEveryRead", "The name of a source is the same every time it is read, with the same case, because the registry reads it once to tell sources apart and the preference list is matched against it later.", StableAsync),
		new("Name_FromSeveralThreadsAtOnce_IsTheSame", "A source is a singleton shared by every credential domain, so its name is the same when it is read from several threads at the same time.", ConcurrentAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IStateSourceContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IStateSourceContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no state source contract scenario named '{name}'.", nameof(name));
	}

	private static Task GrammarAsync(IStateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string? name = harness.Source.Name;
		ContractCheck.True(SeamContractSupport.IsSourceName(name), $"The name {ContractCheck.Describe(name)} is not a name of a source: one to 64 letters, digits, dots, hyphens and underscores.");
		return Task.CompletedTask;
	}

	private static Task StableAsync(IStateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string first = harness.Source.Name;
		for (int read = 0; read < 4; read++)
		{
			ContractCheck.Equal(first, harness.Source.Name, "the name of the source on a later read");
		}

		return Task.CompletedTask;
	}

	private static async Task ConcurrentAsync(IStateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string first = harness.Source.Name;
		List<Func<Task>> readers = [];
		for (int reader = 0; reader < READERS; reader++)
		{
			readers.Add(() =>
			{
				for (int read = 0; read < 16; read++)
				{
					ContractCheck.Equal(first, harness.Source.Name, "the name of the source read from another thread");
				}

				return Task.CompletedTask;
			});
		}

		await SeamContractSupport.RunTogetherAsync(readers, "concurrent reads of the name from several threads", cancellationToken).ConfigureAwait(false);
	}
}
