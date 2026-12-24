// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// Gives a parser valid inputs and then seeded mutations of them, and checks of each that the parser returns in time,
/// allocates no more than the input justifies and throws only what it documents.
/// </summary>
/// <remarks>
/// <para>
/// The same seed makes the same mutations. Keys and signatures are made anew by each run, so a failure prints the whole
/// input, shortened as far as it keeps failing the same way.
/// </para>
/// <para>
/// <c>SSH_FUZZ_SEED</c> replaces the seed and <c>SSH_FUZZ_SCALE</c> multiplies the number of inputs, for a longer run
/// than the one of the build.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a parser throws is what is judged.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The seeded sequence makes a run repeatable.")]
internal static class Fuzzer
{
	private const long ALLOCATION_BASE = 8 * 1024 * 1024;
	private const long ALLOCATION_PER_BYTE = 1024;
	private const int DEFAULT_SEED = 20261224;
	private static readonly TimeSpan CaseTime = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan RunTime = TimeSpan.FromMinutes(3);

	private static readonly uint[] Numbers = [0, 1, 2, 3, 4, 5, 8, 16, 31, 32, 33, 127, 128, 255, 256, 65535, 65536, 262144, 262145, 0x00ff_ffff, 0x7fff_fffe, 0x7fff_ffff, 0x8000_0000, 0xffff_fffc, 0xffff_ffff];

	private static readonly string[] Tokens = ["\r\n", "\n", "\r", " ", "\t", "\0", ",", ":", "=", "\"", "\\", "-----", "*", "?", "!", "@", "|1|", "[", "]", "%", "/", "..", "-1", "4294967296", "ssh-rsa", "BEGIN", "HTTP/1.1", "é"];

	/// <summary>Gets the seed of this run.</summary>
	public static int Seed { get; } = Setting("SSH_FUZZ_SEED", DEFAULT_SEED);

	private static int Scale { get; } = Math.Max(1, Setting("SSH_FUZZ_SCALE", 1));

	/// <summary>Runs a parser over the corpus and its mutations.</summary>
	/// <param name="corpus">Valid inputs, each of which the parser has to accept.</param>
	/// <param name="parse">The parser.</param>
	/// <param name="iterations">How many mutated inputs it is given.</param>
	/// <param name="documented">What it may throw, derived types included.</param>
	/// <returns>A task that completes when every input was tried.</returns>
	public static Task RunAsync(IReadOnlyList<byte[]> corpus, Action<byte[]> parse, int iterations, params Type[] documented) =>
		RunAsync(corpus, (input, _) =>
		{
			parse(input);

			return Task.CompletedTask;
		}, iterations, documented);

	/// <inheritdoc cref="RunAsync(IReadOnlyList{byte[]}, Action{byte[]}, int, Type[])"/>
	public static Task RunAsync(IReadOnlyList<byte[]> corpus, Func<byte[], CancellationToken, Task> parse, int iterations, params Type[] documented)
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		byte[] current = [];
		int number = 0;

		Task run = Task.Run(
			async () =>
			{
				foreach (byte[] seed in corpus)
				{
					current = seed;

					// A seed the parser refuses would leave everything behind the first check untried.
					if (await TryAsync(parse, seed, token) is Exception refused)
					{
						Assert.Fail($"A valid input of the corpus was refused: {refused}\n{Convert.ToBase64String(seed)}");
					}
				}

				Random random = new(Seed);

				for (number = 0; number < iterations * Scale; number++)
				{
					token.ThrowIfCancellationRequested();
					current = Mutate(corpus, random);

					if (await FaultAsync(parse, current, documented, token) is { } fault)
					{
						byte[] small = await ShrinkAsync(parse, current, documented, fault.Kind, token);
						Assert.Fail($"{fault.Text}\nSeed {Seed}, input {number}; {small.Length} bytes, base64:\n{Convert.ToBase64String(small)}\nas text:\n{Printable(small)}");
					}
				}
			},
			token);

		return WatchAsync();

		async Task WatchAsync()
		{
			try
			{
				await run.WaitAsync(RunTime * Scale, token);
			}
			catch (TimeoutException)
			{
				Assert.Fail($"The parser did not return. Seed {Seed}, input {number}, base64:\n{Convert.ToBase64String(current)}");
			}
		}
	}

	private static async Task<Exception?> TryAsync(Func<byte[], CancellationToken, Task> parse, byte[] input, CancellationToken token)
	{
		try
		{
			await parse(input, token).WaitAsync(CaseTime, token);

			return null;
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	private static async Task<(string Kind, string Text)?> FaultAsync(Func<byte[], CancellationToken, Task> parse, byte[] input, Type[] documented, CancellationToken token)
	{
		byte[] copy = [.. input];
		long before = GC.GetAllocatedBytesForCurrentThread();
		int thread = Environment.CurrentManagedThreadId;
		Exception? thrown = null;

		try
		{
			Task task = parse(copy, token);

			if (!task.IsCompleted)
			{
				thread = -1;
			}

			await task.WaitAsync(CaseTime, token);
		}
		catch (Exception exception)
		{
			thrown = exception;
		}

		// The count is of one thread, so it is read only where the whole case ran on it.
		long allocated = thread == Environment.CurrentManagedThreadId ? GC.GetAllocatedBytesForCurrentThread() - before : 0;

		if (thrown is TimeoutException)
		{
			return ("hang", $"The parser did not return within {CaseTime}.");
		}

		if (thrown is not null && !Array.Exists(documented, type => type.IsInstanceOfType(thrown)))
		{
			return (thrown.GetType().FullName!, $"An exception that is not documented: {thrown}");
		}

		return allocated > ALLOCATION_BASE + (ALLOCATION_PER_BYTE * input.Length)
			? ("allocation", $"{allocated} bytes were allocated for an input of {input.Length} bytes.")
			: null;
	}

	// Cuts out ever smaller pieces for as long as the same fault stays.
	private static async Task<byte[]> ShrinkAsync(Func<byte[], CancellationToken, Task> parse, byte[] input, Type[] documented, string kind, CancellationToken token)
	{
		if (kind == "hang")
		{
			return input;
		}

		byte[] smallest = input;
		int tries = 0;

		for (int piece = smallest.Length / 2; piece > 0 && tries < 4000; piece /= 2)
		{
			for (int start = 0; start + piece <= smallest.Length && tries < 4000; tries++)
			{
				byte[] candidate = [.. smallest.AsSpan(0, start), .. smallest.AsSpan(start + piece)];

				if ((await FaultAsync(parse, candidate, documented, token))?.Kind == kind)
				{
					smallest = candidate;
				}
				else
				{
					start += piece;
				}
			}
		}

		return smallest;
	}

	/// <summary>Makes one mutation of an input of the corpus.</summary>
	/// <param name="corpus">The valid inputs.</param>
	/// <param name="random">The source of the choices.</param>
	/// <returns>The mutated input.</returns>
	public static byte[] Mutate(IReadOnlyList<byte[]> corpus, Random random)
	{
		if (random.Next(50) == 0)
		{
			byte[] noise = new byte[random.Next(256)];
			random.NextBytes(noise);

			return noise;
		}

		List<byte> data = [.. corpus[random.Next(corpus.Count)]];
		int changes = 1 + random.Next(random.Next(4) == 0 ? 8 : 2);

		for (int change = 0; change < changes; change++)
		{
			int at = data.Count == 0 ? 0 : random.Next(data.Count);

			// Lengths and counts stand near the start more often than anywhere else.
			if (random.Next(3) == 0)
			{
				at = Math.Min(at, random.Next(48));
			}

			int count = data.Count == 0 ? 0 : 1 + random.Next(Math.Min(data.Count - at, random.Next(4) == 0 ? data.Count : 8));

			switch (random.Next(10))
			{
				case 0 when data.Count > 0:
					data[at] ^= (byte)(1 << random.Next(8));
					break;
				case 1 when data.Count > 0:
					data[at] = (byte)random.Next(256);
					break;
				case 2 or 3 when data.Count >= 4:
					at = Math.Min(at, data.Count - 4);
					byte[] number = new byte[4];
					uint old = BinaryPrimitives.ReadUInt32BigEndian([data[at], data[at + 1], data[at + 2], data[at + 3]]);
					uint value = random.Next(3) == 0 ? unchecked(old + (uint)(random.Next(9) - 4)) : Numbers[random.Next(Numbers.Length)];
					BinaryPrimitives.WriteUInt32BigEndian(number, value);

					for (int index = 0; index < 4; index++)
					{
						data[at + index] = number[index];
					}

					break;
				case 4:
					data.RemoveRange(at, data.Count - at);
					break;
				case 5 when data.Count > 0:
					data.RemoveRange(at, count);
					break;
				case 6 when data.Count is > 0 and < 8192:
					List<byte> piece = data.GetRange(at, count);

					for (int repeat = random.Next(10) == 0 ? 200 : 1; repeat > 0 && data.Count < 65536; repeat--)
					{
						data.InsertRange(at, piece);
					}

					break;
				case 7:
					byte[] other = corpus[random.Next(corpus.Count)];
					int from = other.Length == 0 ? 0 : random.Next(other.Length);
					data.RemoveRange(at, data.Count - at);
					data.AddRange(other.AsSpan(from));
					break;
				case 8:
					data.InsertRange(at, Encoding.UTF8.GetBytes(Tokens[random.Next(Tokens.Length)]));
					break;
				default:
					byte[] added = new byte[1 + random.Next(random.Next(20) == 0 ? 4096 : 16)];

					if (random.Next(2) == 0)
					{
						random.NextBytes(added);
					}
					else
					{
						added.AsSpan().Fill((byte)(random.Next(2) == 0 ? 'A' : random.Next(256)));
					}

					data.InsertRange(random.Next(2) == 0 ? at : data.Count, added);
					break;
			}
		}

		return [.. data];
	}

	private static string Printable(byte[] input) =>
		string.Concat(input.Take(2000).Select(static value => value is >= 32 and < 127 ? ((char)value).ToString() : $"\\x{value:x2}"));

	private static int Setting(string name, int otherwise) =>
		int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : otherwise;
}
