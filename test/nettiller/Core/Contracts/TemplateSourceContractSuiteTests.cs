// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using GoldBull.NetTiller.Core.Parsing;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the template source contract suite itself: a source that keeps the contract passes every scenario, and the same source made to break one clause fails the scenario of that clause, with a message that starts
/// with the name of the scenario. Every scenario has at least one such failing example. The source that keeps the contract is the reference double of these tests; the source of the core that is held in memory is run
/// against the same scenarios in <see cref="CoreSeamContractTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSourceContractSuiteTests
{
	private const string NAMES_ONCE = "Names_OfTheSource_ListEachNameOnce";

	private const string NAMES_STABLE = "Names_ReadTwice_ListTheSameNamesInTheSameOrder";

	private const string EMPTY = "Names_OfAnEmptySource_AreEmpty";

	private const string CONTENT = "Open_OfEveryListedName_GivesReadableContentFromTheStart";

	private const string INDEPENDENT = "Open_Twice_GivesIndependentStreams";

	private const string ABSENT = "Open_OfAnAbsentName_ThrowsFileNotFoundException";

	private const string NULL_NAME = "Open_WithANullName_ThrowsArgumentNullException";

	private const string CONCURRENT = "Calls_FromSeveralThreadsAtOnce_EachGetTheWholeSource";

	private static readonly TimeSpan _rendezvousBound = TimeSpan.FromSeconds(10);

	private static readonly string[] _names = ["alpha", "bravo", "charlie"];

	private static readonly Dictionary<string, byte[]> _contents = new()
	{
		["alpha"] = Encoding.UTF8.GetBytes("alpha-content"),
		["bravo"] = Encoding.UTF8.GetBytes("bravo-content-that-is-longer"),
		["charlie"] = Encoding.UTF8.GetBytes("charlie-content"),
	};

	private enum Fault
	{
		None,
		ListsANameTwice,
		ListsANullName,
		ReturnsNullNames,
		ReversesTheOrderOnEveryRead,
		LosesANameAfterTheFirstRead,
		EmptySourceListsAName,
		EmptySourceReturnsNullNames,
		ReturnsNullForAListedName,
		ThrowsForAListedName,
		ReturnsAWriteOnlyStream,
		ReturnsAStreamAtTheEnd,
		ReturnsOtherContent,
		ReturnsTheSameStreamEveryTime,
		SharesThePositionBetweenStreams,
		DisposingOneStreamDisposesTheOthers,
		ReturnsAStreamForAnAbsentName,
		ReturnsNullForAnAbsentName,
		ThrowsAnotherExceptionForAnAbsentName,
		ReturnsAStreamForANullName,
		ThrowsArgumentExceptionForANullName,
		NamesTheWrongParameterForANullName,
		ThrowsFileNotFoundForANullName,
		MixesUpContentWhenCallsOverlap,
		LosesNamesWhenCallsOverlap,
	}

	// A source broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(NAMES_ONCE, Fault.ListsANameTwice, "The source lists the name \"alpha\" more than once; a source holds each name once."),
		(NAMES_ONCE, Fault.ListsANullName, "The source lists a null name; a name is text."),
		(NAMES_ONCE, Fault.ReturnsNullNames, "the names of the source: expected a value but was null."),
		(NAMES_STABLE, Fault.ReversesTheOrderOnEveryRead, "the names of the source on a later read: expected \"alpha, bravo, charlie\" but was \"charlie, bravo, alpha\"."),
		(NAMES_STABLE, Fault.LosesANameAfterTheFirstRead, "the names of the source on a later read: expected \"alpha, bravo, charlie\" but was \"alpha, bravo\"."),
		(EMPTY, Fault.EmptySourceListsAName, "the number of names of a source that holds nothing: expected 0 but was 1."),
		(EMPTY, Fault.EmptySourceReturnsNullNames, "the names of a source that holds nothing: expected a value but was null."),
		(CONTENT, Fault.ReturnsNullForAListedName, "Open of the listed name \"alpha\" returned null; it returns a stream."),
		(CONTENT, Fault.ThrowsForAListedName, "Open of the listed name \"alpha\" threw FileNotFoundException; a name that the source lists opens."),
		(CONTENT, Fault.ReturnsAWriteOnlyStream, "The stream of the resource \"alpha\" is not readable; the caller reads it."),
		(CONTENT, Fault.ReturnsAStreamAtTheEnd, "The stream of the resource \"alpha\" is positioned at 13, but a new stream is positioned at its start."),
		(CONTENT, Fault.ReturnsOtherContent, "the content of the resource \"alpha\": the bytes differ at index 0 (expected length 13, actual length 15)."),
		(INDEPENDENT, Fault.ReturnsTheSameStreamEveryTime, "Two calls of Open for \"alpha\" returned the same stream object; every call returns a new stream."),
		(INDEPENDENT, Fault.SharesThePositionBetweenStreams, "the content of the second stream of the resource \"alpha\" after the first was read and disposed: the bytes differ at index 0 (expected length 13, actual length 0)."),
		(INDEPENDENT, Fault.DisposingOneStreamDisposesTheOthers, "Reading the second stream of the resource \"alpha\" after the first was read and disposed threw ObjectDisposedException; a stream that Open returns is readable until the caller disposes it."),
		(ABSENT, Fault.ReturnsAStreamForAnAbsentName, "Open of the name \"no-such-resource\", which the source does not hold: expected FileNotFoundException but Open returned a stream."),
		(ABSENT, Fault.ReturnsNullForAnAbsentName, "Open of the name \"no-such-resource\", which the source does not hold: expected FileNotFoundException but Open returned null."),
		(ABSENT, Fault.ThrowsAnotherExceptionForAnAbsentName, "Open of the name \"no-such-resource\", which the source does not hold: expected FileNotFoundException but KeyNotFoundException was thrown."),
		(NULL_NAME, Fault.ReturnsAStreamForANullName, "Open of a null name: expected ArgumentNullException but Open returned a stream."),
		(NULL_NAME, Fault.ThrowsArgumentExceptionForANullName, "Open of a null name: expected ArgumentNullException but ArgumentException was thrown."),
		(NULL_NAME, Fault.NamesTheWrongParameterForANullName, "the name of the parameter in the exception of Open for a null name: expected \"name\" but was \"key\"."),
		(NULL_NAME, Fault.ThrowsFileNotFoundForANullName, "Open of a null name: expected ArgumentNullException but FileNotFoundException was thrown."),
		(CONCURRENT, Fault.MixesUpContentWhenCallsOverlap, "the content of the resource \"alpha\" that a concurrent caller read, compared with what a call alone reads: the bytes differ at index 0 (expected length 13, actual length 8)."),
		(CONCURRENT, Fault.LosesNamesWhenCallsOverlap, "the names that a concurrent caller read, compared with the names that a call alone reads: expected \"alpha, bravo, charlie\" but was \"alpha, bravo\"."),
	];

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. TemplateSourceContractScenarios.All.Select(static scenario => scenario.Name)];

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

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a source that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnASourceThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a source broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenSource_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. TemplateSourceContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheEightOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([NAMES_ONCE, NAMES_STABLE, EMPTY, CONTENT, INDEPENDENT, ABSENT, NULL_NAME, CONCURRENT], TemplateSourceContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(TemplateSourceContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that the scenario of the empty source is not applicable to a harness that cannot make one.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task EmptyScenario_OnAHarnessThatCannotBeEmpty_IsNotApplicable()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, canBeEmpty: false);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ContractNotApplicableException>(() => TemplateSourceContractScenarios.Find(EMPTY).RunAsync(harness, Ct));
	}

	/// <summary>
	/// Verifies that the scenarios that open a resource are not applicable to a source that holds nothing, so that a source without resources is not reported as passing them.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(CONTENT)]
	[InlineData(INDEPENDENT)]
	[InlineData(CONCURRENT)]
	public async Task OpeningScenario_OnASourceThatHoldsNothing_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, mainIsEmpty: true);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ContractNotApplicableException>(() => TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));
	}

	/// <summary>
	/// Verifies that the scenarios of the names, of an absent name and of a null name pass for a source that holds nothing: they do not need a resource.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(NAMES_ONCE)]
	[InlineData(NAMES_STABLE)]
	[InlineData(ABSENT)]
	[InlineData(NULL_NAME)]
	public async Task NameScenario_OnASourceThatHoldsNothing_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, mainIsEmpty: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a harness that does not know the content of its source does not have the content judged: the scenario compares the streams of the source with one another and nothing else.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task ContentScenario_OnAHarnessThatDoesNotKnowTheContent_JudgesNoContent()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.ReturnsOtherContent, knowsContent: false);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => TemplateSourceContractScenarios.Find(CONTENT).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the scenario of an absent name probes a name that the source does not list, even when the source lists the name that the scenario would try first.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task AbsentScenario_OnASourceThatListsTheFirstCandidate_ProbesAnotherName()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, extraListedName: "no-such-resource");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => TemplateSourceContractScenarios.Find(ABSENT).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that unknown or blank scenario names are refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => TemplateSourceContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => TemplateSourceContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => TemplateSourceContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault, bool canBeEmpty = true, bool mainIsEmpty = false, bool knowsContent = true, string? extraListedName = null) : ITemplateSourceContractHarness
	{
		private readonly BrokenSource _source = new(fault, mainIsEmpty, extraListedName);

		private BrokenSource? _emptySource;

		public TemplateSourceContractCapabilities Capabilities { get; } = new() { CanBeEmpty = canBeEmpty };

		public ITemplateSource Source => _source;

		public IReadOnlyDictionary<string, byte[]> Contents { get; } = knowsContent && !mainIsEmpty ? _contents : new Dictionary<string, byte[]>();

		public ValueTask<ITemplateSource> CreateEmptySourceAsync(CancellationToken cancellationToken)
		{
			_emptySource = new BrokenSource(fault, empty: true, extraListedName: null);
			return ValueTask.FromResult<ITemplateSource>(_emptySource);
		}

		public ValueTask DisposeAsync()
		{
			_source.Dispose();
			_emptySource?.Dispose();
			return ValueTask.CompletedTask;
		}
	}

	// A source of three resources that is broken in one place, or in none. A fault that needs calls in flight together makes the first two calls wait for each other, bounded, and the later calls pass.
	private sealed class BrokenSource(Fault fault, bool empty, string? extraListedName) : ITemplateSource, IDisposable
	{
		private readonly CountdownEvent _openPair = new(2);

		private readonly CountdownEvent _namesPair = new(2);

		private readonly Lock _gate = new();

		private readonly List<SiblingStream> _siblings = [];

		private int _nameReads;

		private int _openArrivals;

		private int _namesArrivals;

		private int _namesWaiting;

		private int _openWaiting;

		private MemoryStream? _shared;

		public IReadOnlyCollection<string> Names
		{
			get
			{
				int read = Interlocked.Increment(ref _nameReads);
				if (empty)
				{
					return fault switch
					{
						Fault.EmptySourceListsAName => ["alpha"],
						Fault.EmptySourceReturnsNullNames => null!,
						_ => [],
					};
				}

				string[] names = ListedNames();
				return fault switch
				{
					Fault.ListsANameTwice => ["alpha", "bravo", "alpha"],
					Fault.ListsANullName => ["alpha", null!, "bravo"],
					Fault.ReturnsNullNames => null!,
					Fault.ReversesTheOrderOnEveryRead when read % 2 == 0 => [.. names.Reverse()],
					Fault.LosesANameAfterTheFirstRead when read > 1 => names[..2],
					Fault.LosesNamesWhenCallsOverlap => NamesOfOverlappingCalls(names),
					_ => names,
				};
			}
		}

		public Stream Open(string name)
		{
			if (name is null)
			{
				return OpenNull();
			}

			if (empty)
			{
				return OpenAbsent(name);
			}

			if (string.Equals(name, extraListedName, StringComparison.Ordinal))
			{
				return OpenListed([1]);
			}

			return _contents.TryGetValue(name, out byte[]? bytes) ? OpenListed(bytes) : OpenAbsent(name);
		}

		public void Dispose()
		{
			_openPair.Dispose();
			_namesPair.Dispose();
			_shared?.Dispose();
		}

		private string[] ListedNames()
		{
			if (empty)
			{
				return [];
			}

			return extraListedName is null ? _names : [.. _names, extraListedName];
		}

		private string[] NamesOfOverlappingCalls(string[] names)
		{
			// The first two calls are the pair, and they are answered wrongly only when they really were in flight together: the second arrives while the first waits. A call whose partner does not arrive within the bound, as
			// when a runner executes the calls one after the other, is answered correctly, so that a runner that does not bring the calls together does not meet the fault.
			int arrival = Interlocked.Increment(ref _namesArrivals);
			if (arrival == 1)
			{
				Volatile.Write(ref _namesWaiting, 1);
				_namesPair.Signal();
				bool met = _namesPair.Wait(_rendezvousBound);
				Volatile.Write(ref _namesWaiting, 0);
				return met ? names[..2] : names;
			}

			if (arrival == 2)
			{
				bool overlapped = Volatile.Read(ref _namesWaiting) == 1;
				_namesPair.Signal();
				return overlapped ? names[..2] : names;
			}

			return names;
		}

		private Stream OpenListed(byte[] bytes)
		{
			switch (fault)
			{
				case Fault.ReturnsNullForAListedName:
					return null!;
				case Fault.ThrowsForAListedName:
					throw new FileNotFoundException("The resource is gone.");
				case Fault.ReturnsAWriteOnlyStream:
					return new WriteOnlyStream(bytes);
				case Fault.ReturnsAStreamAtTheEnd:
					return new MemoryStream(bytes, writable: false) { Position = bytes.Length };
				case Fault.ReturnsOtherContent:
					return new MemoryStream(Encoding.UTF8.GetBytes("not the content"), writable: false);
				case Fault.ReturnsTheSameStreamEveryTime:
					lock (_gate)
					{
						return _shared ??= new MemoryStream(bytes, writable: false);
					}

				case Fault.SharesThePositionBetweenStreams:
					lock (_gate)
					{
						_shared ??= new MemoryStream(bytes, writable: false);
						return new PositionSharingStream(_shared);
					}

				case Fault.DisposingOneStreamDisposesTheOthers:
					lock (_gate)
					{
						SiblingStream sibling = new(bytes, _siblings);
						_siblings.Add(sibling);
						return sibling;
					}

				case Fault.MixesUpContentWhenCallsOverlap:
					return OpenOfOverlappingCalls(bytes);
				default:
					return new MemoryStream(bytes, writable: false);
			}
		}

		// The first two calls are the pair, and they get the wrong content only when they really were in flight together, as for the names.
		private MemoryStream OpenOfOverlappingCalls(byte[] bytes)
		{
			int arrival = Interlocked.Increment(ref _openArrivals);
			bool mixedUp = false;
			if (arrival == 1)
			{
				Volatile.Write(ref _openWaiting, 1);
				_openPair.Signal();
				mixedUp = _openPair.Wait(_rendezvousBound);
				Volatile.Write(ref _openWaiting, 0);
			}
			else if (arrival == 2)
			{
				mixedUp = Volatile.Read(ref _openWaiting) == 1;
				_openPair.Signal();
			}

			return mixedUp ? new MemoryStream(Encoding.UTF8.GetBytes("mixed-up"), writable: false) : new MemoryStream(bytes, writable: false);
		}

		private MemoryStream OpenAbsent(string name) => fault switch
		{
			Fault.ReturnsAStreamForAnAbsentName => new MemoryStream(),
			Fault.ReturnsNullForAnAbsentName => null!,
			Fault.ThrowsAnotherExceptionForAnAbsentName => throw new KeyNotFoundException("No such resource."),
			_ => throw new FileNotFoundException("The source holds no such resource.", name),
		};

		private MemoryStream OpenNull() => fault switch
		{
			Fault.ReturnsAStreamForANullName => new MemoryStream(),
			Fault.ThrowsArgumentExceptionForANullName => throw new ArgumentException("The name is null.", "name"),
			Fault.NamesTheWrongParameterForANullName => throw new ArgumentNullException("key"),
			Fault.ThrowsFileNotFoundForANullName => throw new FileNotFoundException("The source holds no resource without a name."),
			_ => throw new ArgumentNullException("name"),
		};
	}

	private sealed class WriteOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
	{
		public override bool CanRead => false;
	}

	// A stream with a position of its own over a content that is shared: it reads from the shared stream, so reading one stream moves every other.
	private sealed class PositionSharingStream(MemoryStream inner) : Stream
	{
		public override bool CanRead => true;

		public override bool CanSeek => true;

		public override bool CanWrite => false;

		public override long Length => inner.Length;

		public override long Position
		{
			get => inner.Position;
			set => inner.Position = value;
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

		public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	// A stream whose disposal disposes every other stream of the same source, as a source does that hands out views of one resource it closes with the first.
	private sealed class SiblingStream : MemoryStream
	{
		private readonly List<SiblingStream> _group;

		private bool _cascaded;

		public SiblingStream(byte[] bytes, List<SiblingStream> group)
			: base(bytes, writable: false) => _group = group;

		protected override void Dispose(bool disposing)
		{
			if (disposing && !_cascaded)
			{
				_cascaded = true;
				foreach (SiblingStream sibling in _group.ToArray())
				{
					sibling.Dispose();
				}
			}

			base.Dispose(disposing);
		}
	}
}
