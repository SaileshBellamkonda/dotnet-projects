// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>One named check of a contract, which any test framework can run.</summary>
/// <typeparam name="TSubject">What is checked: an implementation, or a harness around one.</typeparam>
/// <remarks>
/// <para>
/// A scenario set lists its scenarios as data: loop over them. A scenario that does not apply to what it is given, such
/// as a tamper check for a cipher that does not authenticate, passes.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshContractScenario<TSubject>
	where TSubject : class
{
	private readonly Func<TSubject, CancellationToken, Task> _run;

	internal SshContractScenario(string name, string clause, Func<TSubject, CancellationToken, Task> run)
	{
		Name = name;
		Clause = clause;
		_run = run;
	}

	/// <summary>Gets the name of the scenario.</summary>
	/// <value>Stable, of the form <c>Subject_Condition_Result</c>.</value>
	public string Name { get; }

	/// <summary>Gets the rule the scenario checks.</summary>
	/// <value>A sentence.</value>
	public string Clause { get; }

	/// <summary>Runs the scenario.</summary>
	/// <param name="subject">What is checked.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the subject kept the rule.</returns>
	/// <exception cref="SshContractViolationException">Thrown when the subject broke the rule.</exception>
	public async Task RunAsync(TSubject subject, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(subject);

		try
		{
			await _run(subject, cancellationToken).ConfigureAwait(false);
		}
		catch (SshContractViolationException violation)
		{
			throw new SshContractViolationException($"{Name}: {violation.Message}", violation);
		}
	}

	/// <inheritdoc/>
	public override string ToString() => Name;
}
