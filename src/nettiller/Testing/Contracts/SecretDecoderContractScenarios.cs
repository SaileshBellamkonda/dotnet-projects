// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="ISecretDecoder"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the decoder side of the secret seam as <see cref="ISecretDecoder"/> documents it: the scheme is a name inside the grammar of schemes; a reference that the decoder knows is decoded to the value exactly as it is
/// to be used; a reference that it does not know is answered with <see langword="null"/> or an empty string and never with an exception; callers that ask at the same time each get the value of their own reference; a token that
/// is already cancelled either cancels the call or lets it answer correctly; and when the infrastructure of the decoder fails, the exception names neither the reference nor the value. A message never carries a reference or a
/// value; it names the position at which a value differs.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class SecretDecoderContractScenarios
{
	private const int ROUNDS = 4;

	/// <summary>Lists the scenarios of the secret decoder contract.</summary>
	/// <value>The scenarios, in the order of the contract: the scheme, a known reference, an unknown reference, concurrency, cancellation, a failing infrastructure.</value>
	public static IReadOnlyList<ContractScenario<ISecretDecoderContractHarness>> All { get; } =
	[
		new("Scheme_OfTheDecoder_IsInsideTheGrammarOfSchemes", "The scheme of a decoder is one to 32 characters: a lower-case letter, then lower-case letters, digits or hyphens, and it is the same every time it is read, because the container reads it to route a reference.", SchemeAsync),
		new("DecodeAsync_OfAKnownReference_ReturnsTheValueExactly", "A reference that the decoder knows is decoded to the value exactly as it is to be used, without a change of its white space or its case, and to the same value every time it is asked.", KnownAsync),
		new("DecodeAsync_OfAnUnknownReference_AnswersNullOrEmpty", "A reference that the decoder does not know is answered with null or an empty string, so that the client reports a fixed failure; the decoder throws only for a failure of its infrastructure.", UnknownAsync),
		new("DecodeAsync_ForSeveralReferencesAtOnce_AnswersEachItsOwn", "A decoder is a singleton called by many calls at once, so callers that ask at the same time each get the value of their own reference, and nothing for a reference that is not known.", ConcurrentAsync),
		new("DecodeAsync_WithACancelledToken_CancelsOrAnswersCorrectly", "DecodeAsync with a token that is already cancelled throws OperationCanceledException or answers as it would with a live token; it never fails otherwise and never answers the value of another reference.", CancelledAsync),
		new("DecodeAsync_WhenTheInfrastructureFails_NamesNeitherTheReferenceNorTheValue", "When the infrastructure behind the decoder fails, the decoder throws or answers nothing, and an exception it throws holds neither the reference nor any value in its message, because the text of an exception reaches logs.", FailingAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ISecretDecoderContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ISecretDecoderContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no secret decoder contract scenario named '{name}'.", nameof(name));
	}

	private static Task SchemeAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		string? scheme = harness.Decoder.Scheme;
		ContractCheck.True(SeamContractSupport.IsSecretScheme(scheme), $"The scheme {ContractCheck.Describe(scheme)} is not inside the grammar of schemes: a lower-case letter, then up to 31 lower-case letters, digits or hyphens.");
		for (int read = 0; read < ROUNDS; read++)
		{
			ContractCheck.Equal(scheme, harness.Decoder.Scheme, "the scheme of the decoder on a later read");
		}

		return Task.CompletedTask;
	}

	private static async Task KnownAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no reference that the decoder knows.");

		for (int index = 0; index < harness.Known.Count; index++)
		{
			for (int round = 1; round <= ROUNDS; round++)
			{
				string? value = await AskAsync(harness.Decoder, harness.Known[index].Reference, $"DecodeAsync for the known reference number {index + 1}", cancellationToken).ConfigureAwait(false);
				AssertSame(harness.Known[index], index, value, $"on call number {round}");
			}
		}
	}

	private static async Task UnknownAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Unknown.Count > 0, "The harness lists no reference that the decoder does not know.");

		for (int index = 0; index < harness.Unknown.Count; index++)
		{
			string? value = await AskAsync(harness.Decoder, harness.Unknown[index], $"DecodeAsync for the unknown reference number {index + 1}", cancellationToken).ConfigureAwait(false);
			ContractCheck.True(string.IsNullOrEmpty(value), $"The decoder answered a value of {value?.Length ?? 0} character(s) for the unknown reference number {index + 1}: it must answer null or an empty string.");
		}
	}

	private static async Task ConcurrentAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no reference that the decoder knows.");

		List<Func<Task>> callers = [];
		for (int round = 0; round < ROUNDS; round++)
		{
			for (int index = 0; index < harness.Known.Count; index++)
			{
				int at = index;
				callers.Add(async () => AssertSame(harness.Known[at], at, await harness.Decoder.DecodeAsync(harness.Known[at].Reference, CancellationToken.None).ConfigureAwait(false), "from a concurrent call"));
			}

			for (int index = 0; index < harness.Unknown.Count; index++)
			{
				int at = index;
				callers.Add(async () => ContractCheck.True(string.IsNullOrEmpty(await harness.Decoder.DecodeAsync(harness.Unknown[at], CancellationToken.None).ConfigureAwait(false)), $"A concurrent DecodeAsync answered a value for the unknown reference number {at + 1}: it must answer null or an empty string."));
			}
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent calls from several callers", cancellationToken).ConfigureAwait(false);
	}

	private static async Task CancelledAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no reference that the decoder knows.");

		for (int index = 0; index < harness.Known.Count; index++)
		{
			string reference = harness.Known[index].Reference;
			(bool completed, string? value) = await SeamContractSupport.CancelsOrCompletesAsync(token => harness.Decoder.DecodeAsync(reference, token).AsTask(), "DecodeAsync").ConfigureAwait(false);
			if (completed)
			{
				AssertSame(harness.Known[index], index, value, "after a call with a cancelled token that completed");
			}
		}

		for (int index = 0; index < harness.Unknown.Count; index++)
		{
			string reference = harness.Unknown[index];
			(bool completed, string? value) = await SeamContractSupport.CancelsOrCompletesAsync(token => harness.Decoder.DecodeAsync(reference, token).AsTask(), "DecodeAsync").ConfigureAwait(false);
			ContractCheck.False(completed && !string.IsNullOrEmpty(value), $"The decoder answered a value for the unknown reference number {index + 1} when it was asked with a cancelled token: it must answer nothing or cancel.");
		}
	}

	private static async Task FailingAsync(ISecretDecoderContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanFail, "The harness cannot make the infrastructure behind the decoder fail.");
		ContractCheck.Requires(harness.Known.Count > 0, "The harness lists no reference that the decoder knows.");

		ISecretDecoder decoder = await harness.CreateDecoderWithFailingInfrastructureAsync(cancellationToken).ConfigureAwait(false);
		for (int index = 0; index < harness.Known.Count; index++)
		{
			KnownSecret known = harness.Known[index];
			try
			{
				string? value = await ContractCheck.CompletesWithinAsync(decoder.DecodeAsync(known.Reference, cancellationToken).AsTask(), TimeSpan.FromSeconds(30), "DecodeAsync over a failing infrastructure", cancellationToken).ConfigureAwait(false);
				ContractCheck.True(string.IsNullOrEmpty(value), $"The decoder answered a value for the known reference number {index + 1} although its infrastructure fails: it must throw or answer nothing.");
			}
			catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
			{
				for (Exception? current = ex; current is not null; current = current.InnerException)
				{
					ContractCheck.False(current.Message.Contains(known.Reference, StringComparison.Ordinal), $"The {current.GetType().Name} that the decoder threw for the known reference number {index + 1} holds the reference in its message; the text of an exception reaches logs, and the reference names where the secret is.");
					foreach (KnownSecret other in harness.Known)
					{
						ContractCheck.False(other.Value.Length > 0 && current.Message.Contains(other.Value, StringComparison.Ordinal), $"The {current.GetType().Name} that the decoder threw for the known reference number {index + 1} holds a value in its message; the text of an exception reaches logs, and a value is the secret.");
					}
				}
			}
		}
	}

	private static async Task<string?> AskAsync(ISecretDecoder decoder, string reference, string subject, CancellationToken cancellationToken)
	{
		try
		{
			return await ContractCheck.CompletesWithinAsync(decoder.DecodeAsync(reference, cancellationToken).AsTask(), TimeSpan.FromSeconds(30), subject, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"{subject} threw {ex.GetType().Name}; a decoder answers a value or nothing, and throws only for a failure of its own infrastructure.");
		}
	}

	// The message gives the number of the reference and the position at which the value differs, and never the reference or the value.
	private static void AssertSame(KnownSecret known, int index, string? value, string when)
	{
		ContractCheck.True(value is not null, $"The decoder answered null for the known reference number {index + 1} {when}.");
		if (string.Equals(known.Value, value, StringComparison.Ordinal))
		{
			return;
		}

		int at = 0;
		int common = Math.Min(known.Value.Length, value!.Length);
		while (at < common && known.Value[at] == value[at])
		{
			at++;
		}

		throw ContractCheck.Fail($"The value that the decoder answered for the known reference number {index + 1} {when} differs from the value the harness lists at index {at} (expected length {known.Value.Length}, actual length {value.Length}): a decoder returns the value exactly as it is to be used.");
	}
}
