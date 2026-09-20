// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What the scenario sets of the single-call seams (audit sink, approval hook, command policy, credential provider, secret decoder, inventory source, state source) share: calls that run together, calls with a token that is
/// already cancelled, and the grammars of the names that those seams use.
/// </summary>
internal static partial class SeamContractSupport
{
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(30);

	/// <summary>Gets a token that is already cancelled.</summary>
	/// <value>A token whose cancellation was requested before the call that gets it.</value>
	internal static CancellationToken Cancelled => new(canceled: true);

	/// <summary>Runs calls at the same time and waits for all of them.</summary>
	/// <param name="calls">The calls; every one starts behind the same gate, so no call starts before all are ready to run.</param>
	/// <param name="subject">What the calls are, in a few words.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when every call has returned; the exception of a call propagates.</returns>
	/// <exception cref="ContractViolationException">A call did not return within the bound of the support, or threw an exception that a scenario does not expect.</exception>
	internal static async Task RunTogetherAsync(IReadOnlyList<Func<Task>> calls, string subject, CancellationToken cancellationToken)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] running =
		[
			.. calls.Select(call => Task.Run(
				async () =>
				{
					await gate.Task.ConfigureAwait(false);
					await call().ConfigureAwait(false);
				},
				CancellationToken.None)),
		];

		gate.SetResult();
		try
		{
			await ContractCheck.CompletesWithinAsync(Task.WhenAll(running), _bound, subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"{subject}: a call threw {ex.GetType().Name}.");
		}
	}

	/// <summary>Makes a call with a token that is already cancelled and tells whether it completed.</summary>
	/// <typeparam name="T">The result of the call.</typeparam>
	/// <param name="call">The call; it gets the cancelled token.</param>
	/// <param name="subject">What is called, in a few words.</param>
	/// <returns>A task that returns <see langword="false"/> and no result when the call ended with an <see cref="OperationCanceledException"/>, and <see langword="true"/> and its result when it completed.</returns>
	/// <exception cref="ContractViolationException">The call threw another exception, or did not return within the bound of the support.</exception>
	internal static async Task<(bool Completed, T? Result)> CancelsOrCompletesAsync<T>(Func<CancellationToken, Task<T>> call, string subject)
	{
		try
		{
			return (true, await ContractCheck.CompletesWithinAsync(call(Cancelled), _bound, subject, CancellationToken.None).ConfigureAwait(false));
		}
		catch (OperationCanceledException)
		{
			return (false, default);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"{subject} with a cancelled token threw {ex.GetType().Name}, but it must cancel or complete.");
		}
	}

	/// <summary>Tells whether a text is a name of a source: one to 64 letters, digits, dots, hyphens and underscores.</summary>
	/// <param name="name">The text.</param>
	/// <returns><see langword="true"/> when the text is such a name.</returns>
	internal static bool IsSourceName(string? name) => name is not null && SourceName().IsMatch(name);

	/// <summary>Tells whether a text is a scheme of a secret decoder: a lower-case letter, then up to 31 lower-case letters, digits or hyphens.</summary>
	/// <param name="scheme">The text.</param>
	/// <returns><see langword="true"/> when the text is such a scheme.</returns>
	internal static bool IsSecretScheme(string? scheme) => scheme is not null && SecretScheme().IsMatch(scheme);

	[GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SourceName();

	[GeneratedRegex(@"\A[a-z][a-z0-9-]{0,31}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SecretScheme();
}
