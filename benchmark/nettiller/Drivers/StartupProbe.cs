// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Measures what an engine costs a process that starts: construction, the first match of each expression, a second construction, and the memory that stays.
/// </summary>
/// <remarks>Each measurement is a process of its own, so that nothing is compiled or cached before it starts.</remarks>
internal static class StartupProbe
{
	private const int PROCESSES = 9;

	/// <summary>Starts the child processes and writes the median of each measure.</summary>
	public static void Run()
	{
		Console.WriteLine($"set\tengine\tpatterns\tconstructMs\tconstructKB\tfirstMatchMs\tfirstMatchKB\tagainMs\tagainKB\tretainedKB\tretainedAfter{SyntheticText.LARGEST / 1000}kKB");
		(string Name, IReadOnlyList<PatternEntry> Entries)[] sets =
		[
			("all", BuiltInPatterns.All),
			("ios-session", BuiltInPatterns.Of(typeof(Cisco.CiscoDriverExtensions).Assembly, "GoldBull.NetTiller.Drivers.Cisco.CiscoIosPlatform", "Descriptor")),
		];
		List<(string, RegexOptions)> generated = [.. GeneratedPatterns.All.Select(Engines.KeyOf)];
		foreach ((string name, IReadOnlyList<PatternEntry> entries) in sets)
		{
			string file = Path.GetTempFileName();
			File.WriteAllLines(file, entries.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{generated.IndexOf(entry.Key)}\t{(int)entry.Options}\t{Convert.ToBase64String(Encoding.UTF8.GetBytes(entry.Pattern))}")));
			foreach (Engine engine in Enum.GetValues<Engine>())
			{
				List<double[]> runs = [];
				for (int run = 0; run < PROCESSES; run++)
				{
					using Process child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["startup-child", engine.ToString(), file]) { RedirectStandardOutput = true })!;
					runs.Add([.. child.StandardOutput.ReadToEnd().Trim().Split('\t').Select(static value => double.Parse(value, CultureInfo.InvariantCulture))]);
					child.WaitForExit();
				}

				IEnumerable<string> medians = Enumerable.Range(0, runs[0].Length).Select(column => runs.Select(run => run[column]).Order().ElementAt(PROCESSES / 2).ToString("F2", CultureInfo.InvariantCulture));
				Console.WriteLine($"{name}\t{engine}\t{entries.Count}\t{string.Join('\t', medians)}");
			}

			File.Delete(file);
		}
	}

	/// <summary>Measures one engine in this process and writes the measures.</summary>
	/// <param name="engine">The engine.</param>
	/// <param name="file">The expressions, as <see cref="Run"/> wrote them.</param>
	public static void Child(Engine engine, string file)
	{
		(int Index, RegexOptions Options, string Pattern)[] entries =
		[
			.. File.ReadLines(file).Select(static line => line.Split('\t'))
				.Select(static fields => (int.Parse(fields[0], CultureInfo.InvariantCulture), (RegexOptions)int.Parse(fields[1], CultureInfo.InvariantCulture), Encoding.UTF8.GetString(Convert.FromBase64String(fields[2])))),
		];
		string reply = SyntheticText.Reply(SyntheticText.MEDIAN);
		string large = SyntheticText.Reply(SyntheticText.LARGEST);
		Regex[] expressions = new Regex[entries.Length];
		long baseline = GC.GetTotalMemory(forceFullCollection: true);

		(double construct, double constructBytes) = Measure(Construct);
		(double first, double firstBytes) = Measure(() => Match(reply));
		double retained = (GC.GetTotalMemory(forceFullCollection: true) - baseline) / 1024.0;
		Match(large);
		double retainedAfter = (GC.GetTotalMemory(forceFullCollection: true) - baseline) / 1024.0;
		(double again, double againBytes) = Measure(Construct);
		Console.WriteLine(string.Join('\t', new[] { construct, constructBytes, first, firstBytes, again, againBytes, retained, retainedAfter }.Select(static value => value.ToString(CultureInfo.InvariantCulture))));

		void Construct()
		{
			for (int index = 0; index < entries.Length; index++)
			{
				// The generated code is reached by its place in the list, so that no reflection runs inside the measure.
				expressions[index] = engine == Engine.Generated ? GeneratedPatterns.All[entries[index].Index]() : Engines.Create(engine, entries[index].Pattern, entries[index].Options);
			}
		}

		void Match(string text)
		{
			foreach (Regex expression in expressions)
			{
				_ = expression.Count(text);
			}
		}
	}

	/// <summary>Writes the size of the code that the source generator made for the built-in expressions.</summary>
	public static void Size()
	{
		const BindingFlags EVERY = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
		Type[] types = [.. typeof(GeneratedPatterns).Assembly.GetTypes().Where(static type => type.FullName!.StartsWith("System.Text.RegularExpressions.Generated", StringComparison.Ordinal))];
		long bytes = types.SelectMany(static type => type.GetMethods(EVERY).Cast<MethodBase>().Concat(type.GetConstructors(EVERY))).Sum(static method => (long)(method.GetMethodBody()?.GetILAsByteArray()?.Length ?? 0));
		Console.WriteLine($"generated types {types.Length}, IL bytes {bytes}, assembly bytes {new FileInfo(typeof(GeneratedPatterns).Assembly.Location).Length}");
	}

	private static (double Milliseconds, double Kilobytes) Measure(Action action)
	{
		long bytes = GC.GetTotalAllocatedBytes(precise: true);
		long start = Stopwatch.GetTimestamp();
		action();
		double milliseconds = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
		return (milliseconds, (GC.GetTotalAllocatedBytes(precise: true) - bytes) / 1024.0);
	}
}
