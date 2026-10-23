// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the secret decoder contract suite itself: a decoder that keeps the contract passes every scenario, and the same decoder made to break one clause fails the scenario of that clause, with a message that starts with
/// the name of the scenario and never carries a reference or a value. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretDecoderContractSuiteTests
{
	private const string SCHEME = "Scheme_OfTheDecoder_IsInsideTheGrammarOfSchemes";

	private const string KNOWN = "DecodeAsync_OfAKnownReference_ReturnsTheValueExactly";

	private const string UNKNOWN = "DecodeAsync_OfAnUnknownReference_AnswersNullOrEmpty";

	private const string CONCURRENT = "DecodeAsync_ForSeveralReferencesAtOnce_AnswersEachItsOwn";

	private const string CANCELLED = "DecodeAsync_WithACancelledToken_CancelsOrAnswersCorrectly";

	private const string FAILING = "DecodeAsync_WhenTheInfrastructureFails_NamesNeitherTheReferenceNorTheValue";

	private const string FIRST_REFERENCE = "ref-alpha-0001";

	private const string FIRST_VALUE = "value-of-alpha-0001";

	private const string SECOND_REFERENCE = "ref-beta-0002";

	private const string SECOND_VALUE = "  value-of-beta-0002  ";

	private const string UNKNOWN_REFERENCE = "ref-missing-9999";

	// A scheme of 33 characters, one more than the grammar allows, and one of 32, the most it allows.
	private const string TOO_LONG_SCHEME = "a99999999999999999999999999999999";

	private const string LONGEST_SCHEME = "a9999999999999999999999999999999";

	private enum Fault
	{
		None,
		HasAnInvalidScheme,
		ChangesTheSchemeOnEveryRead,
		TrimsTheValue,
		AnswersNullForAKnownReference,
		AnswersAValueForAnUnknownReference,
		ThrowsForAnUnknownReference,
		AnswersNullToKnownReferencesInFlightTogether,
		AnswersTheWrongValueOnACancelledToken,
		ThrowsOnACancelledToken,
		AnswersAValueForAnUnknownReferenceOnACancelledToken,
		LeaksTheReferenceInTheException,
		LeaksAValueInTheException,
		LeaksTheReferenceInTheInnerException,
		AnswersTheValueWhileFailing,
		HasAnUppercaseScheme,
		HasASchemeThatStartsWithADigit,
		HasATooLongScheme,
		HasAnEmptyScheme,
		HasAnUnderscoreScheme,
		HasAnUppercaseLetterAfterTheFirst,
		HasAHyphenFirstScheme,
		CancelsOnACancelledToken,
		AnswersNullOnACancelledToken,
	}

	// A decoder broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(SCHEME, Fault.HasAnInvalidScheme, "The scheme \"Vault_1\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasAnUppercaseScheme, "The scheme \"Vault\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasASchemeThatStartsWithADigit, "The scheme \"1vault\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasATooLongScheme, "The scheme \"" + TOO_LONG_SCHEME + "\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasAnEmptyScheme, "The scheme \"\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasAnUnderscoreScheme, "The scheme \"vault_1\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasAnUppercaseLetterAfterTheFirst, "The scheme \"vaUlt\" is not inside the grammar of schemes"),
		(SCHEME, Fault.HasAHyphenFirstScheme, "The scheme \"-vault\" is not inside the grammar of schemes"),
		(SCHEME, Fault.ChangesTheSchemeOnEveryRead, "the scheme of the decoder on a later read: expected \"double1\" but was \"double2\"."),
		(KNOWN, Fault.TrimsTheValue, "The value that the decoder answered for the known reference number 2 on call number 1 differs from the value the harness lists at index 0 (expected length 22, actual length 18)"),
		(KNOWN, Fault.AnswersNullForAKnownReference, "The decoder answered null for the known reference number 1 on call number 1."),
		(UNKNOWN, Fault.AnswersAValueForAnUnknownReference, "The decoder answered a value of 15 character(s) for the unknown reference number 1: it must answer null or an empty string."),
		(UNKNOWN, Fault.ThrowsForAnUnknownReference, "DecodeAsync for the unknown reference number 1 threw KeyNotFoundException; a decoder answers a value or nothing, and throws only for a failure of its own infrastructure."),
		(CONCURRENT, Fault.AnswersNullToKnownReferencesInFlightTogether, "The decoder answered null for the known reference number"),
		(CANCELLED, Fault.AnswersTheWrongValueOnACancelledToken, "after a call with a cancelled token that completed differs from the value the harness lists"),
		(CANCELLED, Fault.ThrowsOnACancelledToken, "DecodeAsync with a cancelled token threw InvalidOperationException, but it must cancel or complete."),
		(CANCELLED, Fault.AnswersAValueForAnUnknownReferenceOnACancelledToken, "The decoder answered a value for the unknown reference number 1 when it was asked with a cancelled token: it must answer nothing or cancel."),
		(CANCELLED, Fault.AnswersNullOnACancelledToken, "The decoder answered null for the known reference number 1 after a call with a cancelled token that completed."),
		(FAILING, Fault.LeaksTheReferenceInTheException, "The IOException that the decoder threw for the known reference number 1 holds the reference in its message"),
		(FAILING, Fault.LeaksAValueInTheException, "The IOException that the decoder threw for the known reference number 1 holds a value in its message"),
		(FAILING, Fault.LeaksTheReferenceInTheInnerException, "The InvalidDataException that the decoder threw for the known reference number 1 holds the reference in its message"),
		(FAILING, Fault.AnswersTheValueWhileFailing, "The decoder answered a value for the known reference number 1 although its infrastructure fails: it must throw or answer nothing."),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, Fault fault, _) in _failures)
			{
				rows.Add(scenario, fault.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. SecretDecoderContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a decoder that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnADecoderThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SecretDecoderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a decoder that cancels a call that it is given with a cancelled token passes every scenario: the interface lets a cancellation of the caller pass through, and this is the run that reaches the branch of the
	/// scenario for a cancellation.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnADecoderThatCancelsACancelledCall_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.CancelsOnACancelledToken, canFail: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SecretDecoderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the schemes at the edges of the grammar are accepted: one character, letters with a digit and a hyphen, and the longest scheme of 32 characters.
	/// </summary>
	/// <param name="scheme">The scheme.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData("a")]
	[InlineData("vault")]
	[InlineData("vault-2")]
	[InlineData(LONGEST_SCHEME)]
	public async Task SchemeScenario_OnASchemeInsideTheGrammar_Passes(string scheme)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: true, scheme);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SecretDecoderContractScenarios.Find(SCHEME).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a decoder broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where, and that the message carries neither a reference nor a value.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenDecoder_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault, canFail: true);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SecretDecoderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(FIRST_REFERENCE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECOND_REFERENCE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(UNKNOWN_REFERENCE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(FIRST_VALUE, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECOND_VALUE.Trim(), failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. SecretDecoderContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheSixOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([SCHEME, KNOWN, UNKNOWN, CONCURRENT, CANCELLED, FAILING], SecretDecoderContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(SecretDecoderContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a harness that cannot make the infrastructure fail has the scenario of the failing infrastructure reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task FailingScenario_WhenTheHarnessCannotFailTheInfrastructure_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: false);

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SecretDecoderContractScenarios.Find(FAILING).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("cannot make the infrastructure", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness that lists no known reference has the scenarios that need one reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(KNOWN)]
	[InlineData(CONCURRENT)]
	[InlineData(CANCELLED)]
	[InlineData(FAILING)]
	public async Task Scenario_OnAHarnessWithoutKnownReferences_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canFail: true) { WithoutKnown = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SecretDecoderContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists no reference that the decoder knows", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => SecretDecoderContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => SecretDecoderContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => SecretDecoderContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault, bool canFail, string? scheme = null) : ISecretDecoderContractHarness
	{
		public bool WithoutKnown { get; init; }

		public SecretDecoderContractCapabilities Capabilities { get; } = new() { CanFail = canFail };

		public ISecretDecoder Decoder { get; } = new BrokenDecoder(fault, failing: false, scheme);

		public IReadOnlyList<KnownSecret> Known => WithoutKnown ? [] : [new(FIRST_REFERENCE, FIRST_VALUE), new(SECOND_REFERENCE, SECOND_VALUE)];

		public IReadOnlyList<string> Unknown { get; } = [UNKNOWN_REFERENCE];

		public ValueTask<ISecretDecoder> CreateDecoderWithFailingInfrastructureAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<ISecretDecoder>(new BrokenDecoder(fault, failing: true, scheme));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class BrokenDecoder(Fault fault, bool failing, string? scheme = null) : ISecretDecoder
	{
		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _reads;

		private int _knownInFlight;

		public string Scheme => scheme ?? fault switch
		{
			Fault.HasAnInvalidScheme => "Vault_1",
			Fault.HasAnUppercaseScheme => "Vault",
			Fault.HasASchemeThatStartsWithADigit => "1vault",
			Fault.HasATooLongScheme => TOO_LONG_SCHEME,
			Fault.HasAnEmptyScheme => string.Empty,
			Fault.HasAnUnderscoreScheme => "vault_1",
			Fault.HasAnUppercaseLetterAfterTheFirst => "vaUlt",
			Fault.HasAHyphenFirstScheme => "-vault",
			Fault.ChangesTheSchemeOnEveryRead => "double" + Interlocked.Increment(ref _reads).ToString(CultureInfo.InvariantCulture),
			_ => "double",
		};

		public async ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(reference);

			string? value = reference switch
			{
				FIRST_REFERENCE => FIRST_VALUE,
				SECOND_REFERENCE => SECOND_VALUE,
				_ => null,
			};

			if (cancellationToken.IsCancellationRequested)
			{
				if (fault == Fault.ThrowsOnACancelledToken)
				{
					throw new InvalidOperationException("cancelled");
				}

				if (fault == Fault.CancelsOnACancelledToken)
				{
					throw new OperationCanceledException(cancellationToken);
				}

				if (fault == Fault.AnswersNullOnACancelledToken && value is not null)
				{
					return null;
				}

				if (fault == Fault.AnswersTheWrongValueOnACancelledToken && value is not null)
				{
					return value == FIRST_VALUE ? SECOND_VALUE : FIRST_VALUE;
				}

				if (fault == Fault.AnswersAValueForAnUnknownReferenceOnACancelledToken && value is null)
				{
					return FIRST_VALUE;
				}
			}

			if (failing)
			{
				return Fail(reference, value);
			}

			if (value is null)
			{
				return fault switch
				{
					Fault.AnswersAValueForAnUnknownReference => "x-default-value",
					Fault.ThrowsForAnUnknownReference => throw new KeyNotFoundException("no secret"),
					_ => null,
				};
			}

			if (fault == Fault.AnswersNullForAKnownReference)
			{
				return null;
			}

			int number = fault == Fault.AnswersNullToKnownReferencesInFlightTogether ? Interlocked.Increment(ref _knownInFlight) : int.MaxValue;
			if (number <= 2)
			{
				// The first two calls for a known reference are the pair: the first waits until the second arrives, so two calls are in flight together whatever the clock or the order in which the callers start; both are
				// answered with nothing. No other call waits.
				if (number == 1)
				{
					await _firstPair.Task.WaitAsync(cancellationToken);
				}
				else
				{
					_firstPair.SetResult();
				}

				return null;
			}

			return fault == Fault.TrimsTheValue ? value.Trim() : value;
		}

		private string? Fail(string reference, string? value) => fault switch
		{
			Fault.LeaksTheReferenceInTheException => throw new IOException($"the vault cannot read {reference}"),
			Fault.LeaksAValueInTheException => throw new IOException($"the vault failed while it held {FIRST_VALUE}"),
			Fault.LeaksTheReferenceInTheInnerException => throw new IOException("the vault cannot be reached", new InvalidDataException($"no answer for {reference}")),
			Fault.AnswersTheValueWhileFailing => value,
			_ => throw new IOException("the vault cannot be reached"),
		};
	}
}
