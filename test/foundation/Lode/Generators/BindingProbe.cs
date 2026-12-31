// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Runtime.Loader;

namespace GoldBull.Lode.Generators;

/// <summary>
/// A compiled program with a generated context of the collection, key and further types, which the binding tests drive.
/// </summary>
internal static class BindingProbe
{
	private const string SOURCE = """"
		using System.Collections.Concurrent;
		using System.Collections.Frozen;
		using System.Collections.Immutable;
		using System.Collections.ObjectModel;
		using System.Globalization;
		using System.Net;
		using System.Text.RegularExpressions;

		[Flags] public enum Access { None = 0, Read = 1, Write = 2, ReadWrite = 3, Delete = 4 }

		[Flags] public enum Bits { A = 1, B = 2 }

		[Flags] public enum Signed { A = 1, High = int.MinValue }

		[Flags] public enum Tiny : sbyte { Low = 1, High = -128 }

		[Flags] public enum Wide : long { Low = 1, High = long.MinValue }

		public enum Color { Red, Crimson = 0, Blue = 1 }

		public sealed record Holder<T>(T V);

		[LodeSerializable(typeof(Holder<Access>))]
		[LodeSerializable(typeof(Holder<Access?>))]
		[LodeSerializable(typeof(Holder<List<Access>>))]
		[LodeSerializable(typeof(Holder<Dictionary<string, Access>>))]
		[LodeSerializable(typeof(Holder<Bits>))]
		[LodeSerializable(typeof(Holder<SortedSet<int>>))]
		[LodeSerializable(typeof(Holder<FrozenSet<int>>))]
		[LodeSerializable(typeof(Holder<ReadOnlyCollection<int>>))]
		[LodeSerializable(typeof(Holder<ReadOnlySet<int>>))]
		[LodeSerializable(typeof(Holder<ObservableCollection<int>>))]
		[LodeSerializable(typeof(Holder<ReadOnlyObservableCollection<int>>))]
		[LodeSerializable(typeof(Holder<LinkedList<int>>))]
		[LodeSerializable(typeof(Holder<Queue<int>>))]
		[LodeSerializable(typeof(Holder<Stack<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableArray<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableList<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableHashSet<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableSortedSet<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableQueue<int>>))]
		[LodeSerializable(typeof(Holder<ImmutableStack<int>>))]
		[LodeSerializable(typeof(Holder<IImmutableList<int>>))]
		[LodeSerializable(typeof(Holder<IImmutableSet<int>>))]
		[LodeSerializable(typeof(Holder<IImmutableQueue<int>>))]
		[LodeSerializable(typeof(Holder<IImmutableStack<int>>))]
		[LodeSerializable(typeof(Holder<SortedSet<string>>))]
		[LodeSerializable(typeof(Holder<FrozenSet<string>>))]
		[LodeSerializable(typeof(Holder<ReadOnlySet<string>>))]
		[LodeSerializable(typeof(Holder<ImmutableHashSet<string>>))]
		[LodeSerializable(typeof(Holder<ImmutableSortedSet<string>>))]
		[LodeSerializable(typeof(Holder<IImmutableSet<string>>))]
		[LodeSerializable(typeof(Holder<SortedDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<SortedList<string, int>>))]
		[LodeSerializable(typeof(Holder<ConcurrentDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<ReadOnlyDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<FrozenDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<ImmutableDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<ImmutableSortedDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<IImmutableDictionary<string, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<Color, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<sbyte, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<byte, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<short, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<ushort, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<int, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<uint, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<long, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<ulong, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<Int128, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<UInt128, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<System.Numerics.BigInteger, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<char, int>>))]
		[LodeSerializable(typeof(Holder<Dictionary<Guid, int>>))]
		[LodeSerializable(typeof(Holder<Memory<byte>>))]
		[LodeSerializable(typeof(Holder<ReadOnlyMemory<byte>>))]
		[LodeSerializable(typeof(Holder<ImmutableArray<byte>>))]
		[LodeSerializable(typeof(Holder<ValueTuple<int>>))]
		[LodeSerializable(typeof(Holder<Tuple<int>>))]
		[LodeSerializable(typeof(Holder<(int, string)>))]
		[LodeSerializable(typeof(Holder<Tuple<int, string>>))]
		[LodeSerializable(typeof(Holder<(int, int, int, int, int, int, int, int, int)>))]
		[LodeSerializable(typeof(Holder<Tuple<int, int, int, int, int, int, int, Tuple<int, int>>>))]
		[LodeSerializable(typeof(Holder<(int A, (int B, int C) D)>))]
		[LodeSerializable(typeof(Holder<KeyValuePair<string, int>>))]
		[LodeSerializable(typeof(Holder<Version>))]
		[LodeSerializable(typeof(Holder<IPEndPoint>))]
		[LodeSerializable(typeof(Holder<IPNetwork>))]
		[LodeSerializable(typeof(Holder<Regex>))]
		[LodeSerializable(typeof(Holder<List<Regex>>))]
		[LodeSerializable(typeof(Holder<Signed>))]
		[LodeSerializable(typeof(Holder<Tiny>))]
		[LodeSerializable(typeof(Holder<Wide>))]
		[LodeSerializable(typeof(Holder<IPAddress>))]
		[LodeSerializable(typeof(Holder<HashSet<long>>))]
		[LodeSerializable(typeof(Holder<FrozenSet<long>>))]
		[LodeSerializable(typeof(Holder<ImmutableHashSet<long>>))]
		[LodeSerializable(typeof(Holder<Dictionary<string, (int, string)>>))]
		[LodeSerializable(typeof(Holder<Access[]>))]
		public sealed partial class Context : LodeSerializerContext;

		public static class Probe
		{
			private static readonly Dictionary<string, Func<byte[], Context, string>> Readers = new()
			{
		#READERS#
			};

			public static string Read(string type, string text, int timeoutMilliseconds)
			{
				var options = timeoutMilliseconds > 0
					? new LodeSerializerOptions { RegexMatchTimeout = TimeSpan.FromMilliseconds(timeoutMilliseconds) }
					: new LodeSerializerOptions();
				return Readers[type](Encoding.UTF8.GetBytes(text), new Context(options));
			}

			public static string Write(string name)
			{
				var context = new Context();
				try
				{
					return name switch
					{
						"flags" => Compact(new Holder<Access>(Access.None), context) + "|" + Compact(new Holder<Access>(Access.Read | Access.Delete), context)
							+ "|" + Compact(new Holder<Access>(Access.Read | Access.Write), context)
							+ "|" + Compact(new Holder<Access>(Access.Read | Access.Write | Access.Delete), context) + "|" + Compact(new Holder<Bits>(0), context),
						"bits8" => Compact(new Holder<Access>((Access)8), context),
						"bits9" => Compact(new Holder<Access>((Access)9), context),
						"enum-key" => Compact(new Holder<Dictionary<Color, int>>(new() { [(Color)7] = 1 }), context),
						"char-key" => Compact(new Holder<Dictionary<char, int>>(new() { ['\uD800'] = 1 }), context),
						"scoped-address" => Compact(new Holder<IPAddress>(IPAddress.Parse("fe80::1%3")), context),
						"scoped-endpoint" => Compact(new Holder<IPEndPoint>(new IPEndPoint(IPAddress.Parse("fe80::1%3"), 80)), context),
						"scoped-network" => Compact(new Holder<IPNetwork>(new IPNetwork(IPAddress.Parse("fe80::%3"), 64)), context),
						"compiled-regex" => Compact(new Holder<Regex>(new Regex("a", RegexOptions.Compiled)), context),
						"default-array" => Compact(new Holder<ImmutableArray<byte>>(default), context),
						_ => throw new ArgumentException(name),
					};
				}
				catch (ArgumentException)
				{
					return "argument";
				}
				catch (InvalidOperationException exception)
				{
					return "throws " + exception.Message.Split(':')[0];
				}
			}

			// The text writer is the one that refuses a text that cannot be written.
			private static string Compact<T>(T value, Context context)
			{
				var output = new System.Buffers.ArrayBufferWriter<byte>();
				var written = new GoldBull.Lode.Canonical.CompactWriter(output).TryWrite(LodeSerializer.SerializeToNode(value, context), out var diagnostic);
				return written ? Encoding.UTF8.GetString(output.WrittenSpan) : "throws " + diagnostic!.Value.Code;
			}

			private static string Run<T>(byte[] utf8, Context context)
			{
				var read = LodeSerializer.Deserialize<Holder<T>>(utf8, context);
				if (!read.Succeeded)
				{
					return "error " + string.Join(" ", read.Diagnostics.Select(d => $"{d.Code}@{d.Column}"));
				}

				var value = read.Value!.V;
				var extra = value switch
				{
					Regex regex => $" {regex.Options} {regex.MatchTimeout.TotalMilliseconds}",
					Enum flags => $" {Convert.ToInt64(flags, CultureInfo.InvariantCulture)}",
					Queue<int> queue => $" {queue.Peek()}",
					Stack<int> stack => $" {stack.Peek()}",
					IImmutableStack<int> immutable when !immutable.IsEmpty => $" {immutable.Peek()}",
					IImmutableQueue<int> queued when !queued.IsEmpty => $" {queued.Peek()}",
					_ => string.Empty,
				};
				return "ok " + Compact(read.Value, context) + extra;
			}
		}
		"""";

	private static readonly Lazy<Func<string, object[], string>> _probe = new(Load);

	/// <summary>Reads a document whose member <c>v</c> has the type of the name, and writes what was bound.</summary>
	public static string Read(string type, string text, int timeoutMilliseconds = 0)
		=> _probe.Value("Read", [type, text, timeoutMilliseconds]);

	/// <summary>Writes a value that the source names.</summary>
	public static string Write(string name)
		=> _probe.Value("Write", [name]);

	private static Func<string, object[], string> Load()
	{
		(Compilation output, GeneratorDriverRunResult result) = GeneratorHarness.Run("using System.Linq;\n" + Source());
		Assert.Empty(result.Diagnostics);
		Assert.Empty(output.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Warning));
		using MemoryStream image = new();
		Assert.True(output.Emit(image).Success);
		image.Position = 0;
		// The source declares the type and its methods, and each returns a string.
		Type probe = new AssemblyLoadContext("binding", isCollectible: true).LoadFromStream(image).GetType("Probe")!;
		return (method, arguments) => (string)probe.GetMethod(method)!.Invoke(null, arguments)!;
	}

	// One reader for each listed type, named as the type is written there.
	private static string Source()
	{
		IEnumerable<string> types = SOURCE.Split('\n')
			.Select(line => line.Trim())
			.Where(line => line.StartsWith("[LodeSerializable(typeof(Holder<", StringComparison.Ordinal))
			.Select(line => line["[LodeSerializable(typeof(Holder<".Length..^">))]".Length]);
		string readers = string.Concat(types.Select(type => $"\t\t{{ \"{type}\", (utf8, context) => Run<{type}>(utf8, context) }},\n"));
		return SOURCE.Replace("#READERS#", readers, StringComparison.Ordinal);
	}
}
