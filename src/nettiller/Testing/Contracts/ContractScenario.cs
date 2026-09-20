// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// One named check of a contract, runnable against any implementation for which a harness exists.
/// </summary>
/// <typeparam name="THarness">The harness an implementation supplies to the scenario set.</typeparam>
/// <remarks>
/// A scenario set (<see cref="TransportContractScenarios"/>, <c>SshChannelProviderContractScenarios</c>, <c>DeviceCapabilityProviderContractScenarios</c>) lists its scenarios as
/// data, so a consumer can run them in any test framework by looping over the list. A scenario throws <see cref="ContractViolationException"/> when the implementation breaks the clause and
/// <see cref="ContractNotApplicableException"/> when the harness cannot exercise it; any other exception is a failure of the implementation under test that the contract does not allow.
/// </remarks>
public sealed class ContractScenario<THarness>
{
	private readonly Func<THarness, CancellationToken, Task> _run;

	/// <summary>Initializes a new instance of the <see cref="ContractScenario{THarness}"/> class.</summary>
	/// <param name="name">The stable name of the scenario, which is also the name of the test that runs it.</param>
	/// <param name="clause">The clause of the contract that the scenario checks, in a sentence.</param>
	/// <param name="run">The check.</param>
	public ContractScenario(string name, string clause, Func<THarness, CancellationToken, Task> run)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentException.ThrowIfNullOrWhiteSpace(clause);
		ArgumentNullException.ThrowIfNull(run);

		Name = name;
		Clause = clause;
		_run = run;
	}

	/// <summary>Gets the stable name of the scenario.</summary>
	/// <value>An identifier of the form <c>Subject_Condition_Result</c>.</value>
	public string Name { get; }

	/// <summary>Gets the clause of the contract that the scenario checks.</summary>
	/// <value>A sentence that names the documented behaviour.</value>
	public string Clause { get; }

	/// <summary>Runs the scenario.</summary>
	/// <param name="harness">The harness of the implementation under test.</param>
	/// <param name="cancellationToken">A token that abandons the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	/// <exception cref="ContractViolationException">The implementation broke the clause; the message starts with the name of the scenario.</exception>
	/// <exception cref="ContractNotApplicableException">The harness cannot exercise the clause.</exception>
	public async Task RunAsync(THarness harness, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(harness);

		try
		{
			await _run(harness, cancellationToken).ConfigureAwait(false);
		}
		catch (ContractViolationException violation)
		{
			throw new ContractViolationException($"{Name}: {violation.Message}", violation);
		}
	}

	/// <inheritdoc/>
	public override string ToString() => Name;
}
