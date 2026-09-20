// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="ITemplateSource"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the source side of the template seam as <see cref="ITemplateSource"/> documents it: the names are listed each once and in the same order every time; a source that holds nothing lists nothing; every listed name
/// opens a new, readable stream that is positioned at its start and holds the content of the resource; two streams of one name are independent of each other; a name that the source does not hold ends in a
/// <see cref="FileNotFoundException"/>; a <see langword="null"/> name ends in an <see cref="ArgumentNullException"/> that names the parameter; and callers that read from several threads at once each get the whole source.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: the scenario of the concurrent calls brings the
/// calls together with a handshake and bounds the wait. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class TemplateSourceContractScenarios
{
	private const int CALLERS = 8;

	private const string ABSENT_NAME = "no-such-resource";

	/// <summary>Lists the scenarios of the template source contract.</summary>
	/// <value>The scenarios, in the order of the contract: the names once, the names again, an empty source, the content, two streams, an absent name, a null name, concurrent calls.</value>
	public static IReadOnlyList<ContractScenario<ITemplateSourceContractHarness>> All { get; } =
	[
		new("Names_OfTheSource_ListEachNameOnce", "The names of a source are a collection that is not null, holds no null name and lists each name once, because the engine takes a name to be one resource.", NamesOnceAsync),
		new("Names_ReadTwice_ListTheSameNamesInTheSameOrder", "The names of a source come in a stable order: reading them again gives the same names in the same order, because a variant is built from them and must not change between two builds.", NamesStableAsync),
		new("Names_OfAnEmptySource_AreEmpty", "A source that holds nothing lists an empty collection and not null, so that an engine reads it without a special case.", EmptyAsync),
		new("Open_OfEveryListedName_GivesReadableContentFromTheStart", "Every name that the source lists opens a readable stream that is positioned at its start and holds the content of the resource, so a caller reads the resource whole from the first call.", ContentAsync),
		new("Open_Twice_GivesIndependentStreams", "Every call of Open returns a new stream: two streams of one name are two objects, reading one does not move the other, and disposing one does not break the other, because the caller of Open disposes its stream.", IndependentAsync),
		new("Open_OfAnAbsentName_ThrowsFileNotFoundException", "A name that the source does not hold ends in a FileNotFoundException, never in a null stream, an empty stream or an exception of another type, so a caller can tell a missing resource from a failure.", AbsentAsync),
		new("Open_WithANullName_ThrowsArgumentNullException", "A null name ends in an ArgumentNullException that names the parameter name, because a null is a fault of the caller and not a resource that is missing.", NullNameAsync),
		new("Calls_FromSeveralThreadsAtOnce_EachGetTheWholeSource", "A source is read at configuration time and when an engine builds its parser, possibly from several threads, so callers that read the names and open every resource at the same time each get the same names and the same content as a call alone.", ConcurrentAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<ITemplateSourceContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<ITemplateSourceContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no template source contract scenario named '{name}'.", nameof(name));
	}

	private static Task NamesOnceAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		IReadOnlyCollection<string> names = ContractCheck.NotNull(harness.Source.Names, "the names of the source");
		HashSet<string> seen = new(StringComparer.Ordinal);
		foreach (string? name in names)
		{
			if (name is null)
			{
				throw ContractCheck.Fail("The source lists a null name; a name is text.");
			}

			ContractCheck.True(seen.Add(name), $"The source lists the name {ContractCheck.Describe(name)} more than once; a source holds each name once.");
		}

		return Task.CompletedTask;
	}

	private static Task NamesStableAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string first = Join(ContractCheck.NotNull(harness.Source.Names, "the names of the source"));
		for (int read = 0; read < 4; read++)
		{
			ContractCheck.Equal(first, Join(ContractCheck.NotNull(harness.Source.Names, "the names of the source on a later read")), "the names of the source on a later read");
		}

		return Task.CompletedTask;
	}

	private static async Task EmptyAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Capabilities.CanBeEmpty, "The harness cannot make a source that holds nothing.");

		ITemplateSource empty = await harness.CreateEmptySourceAsync(cancellationToken).ConfigureAwait(false);
		IReadOnlyCollection<string> names = ContractCheck.NotNull(empty.Names, "the names of a source that holds nothing");
		ContractCheck.Equal(0, names.Count, "the number of names of a source that holds nothing");
	}

	private static async Task ContentAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string[] names = ListedNames(harness.Source);
		ContractCheck.Requires(names.Length > 0, "The source holds no resource to open.");

		foreach (string name in names)
		{
			Stream stream = OpenListed(harness.Source, name);
			try
			{
				ContractCheck.True(stream.CanRead, $"The stream of the resource {ContractCheck.Describe(name)} is not readable; the caller reads it.");
				if (stream.CanSeek)
				{
					ContractCheck.True(stream.Position == 0, $"The stream of the resource {ContractCheck.Describe(name)} is positioned at {stream.Position}, but a new stream is positioned at its start.");
				}

				byte[] bytes = await ReadAllAsync(stream, $"the stream of the resource {ContractCheck.Describe(name)}", cancellationToken).ConfigureAwait(false);
				if (harness.Contents.TryGetValue(name, out byte[]? expected))
				{
					ContractCheck.EqualBytes(expected, bytes, $"the content of the resource {ContractCheck.Describe(name)}");
				}
			}
			finally
			{
				await stream.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Both streams are disposed in the finally blocks; the analyzer does not follow the nested try statements and the early disposal of the first stream, which is the point of the scenario.")]
	private static async Task IndependentAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string[] names = ListedNames(harness.Source);
		ContractCheck.Requires(names.Length > 0, "The source holds no resource to open.");

		foreach (string name in names)
		{
			string described = ContractCheck.Describe(name);
			Stream first = OpenListed(harness.Source, name);
			try
			{
				Stream second = OpenListed(harness.Source, name);
				try
				{
					ContractCheck.False(ReferenceEquals(first, second), $"Two calls of Open for {described} returned the same stream object; every call returns a new stream.");

					byte[] readFirst = await ReadAllAsync(first, $"the first stream of the resource {described}", cancellationToken).ConfigureAwait(false);
					await first.DisposeAsync().ConfigureAwait(false);

					string subject = $"the second stream of the resource {described} after the first was read and disposed";
					byte[] readSecond = await ReadAllAsync(second, subject, cancellationToken).ConfigureAwait(false);
					ContractCheck.EqualBytes(readFirst, readSecond, $"the content of {subject}");
				}
				finally
				{
					await second.DisposeAsync().ConfigureAwait(false);
				}
			}
			finally
			{
				await first.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private static Task AbsentAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		string absent = AbsentName(ListedNames(harness.Source));
		_ = OpenExpectingAnException<FileNotFoundException>(harness.Source, absent, $"Open of the name {ContractCheck.Describe(absent)}, which the source does not hold");
		return Task.CompletedTask;
	}

	private static Task NullNameAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		ArgumentNullException failure = OpenExpectingAnException<ArgumentNullException>(harness.Source, null, "Open of a null name");
		ContractCheck.Equal("name", failure.ParamName, "the name of the parameter in the exception of Open for a null name");
		return Task.CompletedTask;
	}

	private static async Task ConcurrentAsync(ITemplateSourceContractHarness harness, CancellationToken cancellationToken)
	{
		// The callers run first and the reference reads come after them, so that no call of the scenario goes in front of the callers and the source meets them as the first calls it gets.
		ITemplateSource source = harness.Source;
		string[][] namesSeen = new string[CALLERS][];
		byte[][][] contentSeen = new byte[CALLERS][][];
		List<Func<Task>> callers = [];
		for (int caller = 0; caller < CALLERS; caller++)
		{
			int slot = caller;
			callers.Add(async () =>
			{
				string[] names = ListedNames(source);
				byte[][] contents = new byte[names.Length][];
				for (int index = 0; index < names.Length; index++)
				{
					Stream stream = OpenListed(source, names[index]);
					try
					{
						contents[index] = await ReadAllAsync(stream, $"the stream of the resource {ContractCheck.Describe(names[index])} in a concurrent call", CancellationToken.None).ConfigureAwait(false);
					}
					finally
					{
						await stream.DisposeAsync().ConfigureAwait(false);
					}
				}

				namesSeen[slot] = names;
				contentSeen[slot] = contents;
			});
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent reads of the names and the streams of the source", cancellationToken).ConfigureAwait(false);

		string[] alone = ListedNames(source);
		byte[][] expected = new byte[alone.Length][];
		for (int index = 0; index < alone.Length; index++)
		{
			Stream stream = OpenListed(source, alone[index]);
			try
			{
				expected[index] = await ReadAllAsync(stream, $"the stream of the resource {ContractCheck.Describe(alone[index])}", cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				await stream.DisposeAsync().ConfigureAwait(false);
			}
		}

		for (int slot = 0; slot < CALLERS; slot++)
		{
			ContractCheck.Equal(Join(alone), Join(namesSeen[slot]), "the names that a concurrent caller read, compared with the names that a call alone reads");
			for (int index = 0; index < alone.Length; index++)
			{
				ContractCheck.EqualBytes(expected[index], contentSeen[slot][index], $"the content of the resource {ContractCheck.Describe(alone[index])} that a concurrent caller read, compared with what a call alone reads");
			}
		}

		ContractCheck.Requires(alone.Length > 0, "The source holds no resource to read from several threads.");
	}

	private static string Join(IEnumerable<string> names) => string.Join(", ", names);

	private static string[] ListedNames(ITemplateSource source)
	{
		IReadOnlyCollection<string> names = ContractCheck.NotNull(source.Names, "the names of the source");
		return [.. names];
	}

	private static string AbsentName(string[] listed)
	{
		string candidate = ABSENT_NAME;
		for (int attempt = 1; listed.Contains(candidate, StringComparer.Ordinal); attempt++)
		{
			candidate = ABSENT_NAME + attempt.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}

		return candidate;
	}

	// Calls Open for a name that it must refuse and returns the exception it threw; when it returned instead, the failure says what it returned, a stream or null, which are two different faults.
	private static TException OpenExpectingAnException<TException>(ITemplateSource source, string? name, string subject)
		where TException : Exception
	{
		Stream? stream;
		try
		{
			stream = source.Open(name!);
		}
		catch (TException expected)
		{
			return expected;
		}
		catch (Exception other) when (other is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"{subject}: expected {typeof(TException).Name} but {other.GetType().Name} was thrown.");
		}

		string returned = stream is null ? "null" : "a stream";
		stream?.Dispose();
		throw ContractCheck.Fail($"{subject}: expected {typeof(TException).Name} but Open returned {returned}.");
	}

	private static Stream OpenListed(ITemplateSource source, string name)
	{
		Stream? stream;
		try
		{
			stream = source.Open(name);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			throw ContractCheck.Fail($"Open of the listed name {ContractCheck.Describe(name)} threw {ex.GetType().Name}; a name that the source lists opens.");
		}

		return stream ?? throw ContractCheck.Fail($"Open of the listed name {ContractCheck.Describe(name)} returned null; it returns a stream.");
	}

	private static async Task<byte[]> ReadAllAsync(Stream stream, string subject, CancellationToken cancellationToken)
	{
		try
		{
			using MemoryStream buffer = new();
			await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
			return buffer.ToArray();
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException or OperationCanceledException))
		{
			throw ContractCheck.Fail($"Reading {subject} threw {ex.GetType().Name}; a stream that Open returns is readable until the caller disposes it.");
		}
	}
}
