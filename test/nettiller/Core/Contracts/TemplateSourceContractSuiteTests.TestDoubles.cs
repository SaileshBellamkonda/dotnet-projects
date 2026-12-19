// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.Parsing;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

public sealed partial class TemplateSourceContractSuiteTests
{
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
			// when a runner executes the calls one after the other, is answered correctly, so that a runner that does not bring the calls together does not meet the fault. The bound is longer than the one of the suite, so how late
			// the runner gets to the second call does not decide the answer.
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
