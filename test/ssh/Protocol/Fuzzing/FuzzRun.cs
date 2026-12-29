// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Ssh.Protocol.Fuzzing;

/// <summary>
/// Runs cases that are each made from one seed, until a count or a time budget is used up. A failure names the seed, and
/// setting <c>SSH_FUZZ_SEED</c> to it runs that case alone.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class FuzzRun
{
	private const string SEED_VARIABLE = "SSH_FUZZ_SEED";

	// A case that runs this much longer than the budget of all cases is taken to hang.
	private static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

	/// <summary>Runs the cases.</summary>
	/// <param name="run">One case, which takes every choice from its <see cref="FuzzCase.Random"/>.</param>
	/// <param name="budget">The time after which no further case starts.</param>
	/// <param name="maximum">The number of cases after which no further case starts.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of cases run.</returns>
	public static async Task<int> CasesAsync(Func<FuzzCase, Task> run, TimeSpan budget, int maximum = 100_000)
	{
		string? replay = Environment.GetEnvironmentVariable(SEED_VARIABLE);
		int first = replay is null ? 1 : int.Parse(replay, CultureInfo.InvariantCulture);
		int last = replay is null ? maximum : first;
		Stopwatch elapsed = Stopwatch.StartNew();
		int count = 0;

		for (int seed = first; seed <= last && (count == 0 || elapsed.Elapsed < budget); seed++, count++)
		{
			await OneAsync(run, seed);
		}

		TestContext.Current.TestOutputHelper?.WriteLine($"{count} fuzz cases, seeds from {first}.");

		return count;
	}

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz case has to come out the same from its seed.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a case throws is reported with its seed.")]
	private static async Task OneAsync(Func<FuzzCase, Task> run, int seed)
	{
		FuzzCase fuzz = new(new Random(seed));

		try
		{
			// On another thread, so that a case that never returns is still reported.
			await Task.Run(() => run(fuzz), TestContext.Current.CancellationToken).WaitAsync(Grace, TestContext.Current.CancellationToken);
		}
		catch (Exception exception) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
		{
			Assert.Fail($"Seed {seed} failed (replay with {SEED_VARIABLE}={seed}). Input: {fuzz.Describe()}\n{exception}");
		}
	}
}

/// <summary>One case: its randomness, and the input it made, for the report of a failure.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class FuzzCase(Random random)
{
	// Enough to see what was sent; the seed gives back the whole input.
	private const int DESCRIBED_BYTES = 256;

	private readonly List<string> _inputs = [];

	public Random Random => random;

	public byte[] Record(byte[] input)
	{
		string shown = Convert.ToHexString(input.AsSpan(0, Math.Min(input.Length, DESCRIBED_BYTES)));
		_inputs.Add(input.Length > DESCRIBED_BYTES ? $"{shown}... ({input.Length} bytes)" : shown);

		return input;
	}

	public string Describe() => _inputs.Count == 0 ? "none" : string.Join(' ', _inputs);
}
