// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// One named check of the contract of <see cref="IConfigArchiveStore"/>.
/// </summary>
public sealed class ConfigArchiveStoreContractScenario
{
	private readonly Func<IConfigArchiveStoreContractHarness, CancellationToken, Task> _run;

	internal ConfigArchiveStoreContractScenario(string name, string clause, Func<IConfigArchiveStoreContractHarness, CancellationToken, Task> run)
	{
		Name = name;
		Clause = clause;
		_run = run;
	}

	/// <summary>Gets the stable name of the scenario.</summary>
	/// <value>The name, which a test can use as the name of its case.</value>
	public string Name { get; }

	/// <summary>Gets the clause of the contract that the scenario checks.</summary>
	/// <value>A sentence that names the documented behaviour.</value>
	public string Clause { get; }

	/// <summary>Runs the scenario.</summary>
	/// <param name="harness">A new harness of the store under test.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="harness"/> is <see langword="null"/>.</exception>
	/// <exception cref="ConfigArchiveStoreContractViolationException">The store broke the clause; the message starts with the name of the scenario.</exception>
	public Task RunAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(harness);

		return RunAndNameAsync(harness, cancellationToken);
	}

	/// <inheritdoc/>
	public override string ToString() => Name;

	private async Task RunAndNameAsync(IConfigArchiveStoreContractHarness harness, CancellationToken cancellationToken)
	{
		try
		{
			await _run(harness, cancellationToken).ConfigureAwait(false);
		}
		catch (ConfigArchiveStoreContractViolationException violation)
		{
			throw new ConfigArchiveStoreContractViolationException($"{Name}: {violation.Message}", violation);
		}
	}
}
