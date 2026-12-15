// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers;

// Without a command this is BenchmarkDotNet (--filter '*'). The commands, one measurement each:
//   inventory              the built-in expressions that are measured
//   emit <file>            writes GeneratedPatterns.g.cs again, needed when a built-in pattern changes
//   match <file>           construction, match time and allocation of every expression and engine
//   hostile <engine> <file> the slowest inputs found for every expression (generated, nonbacktracking, interpreted)
//   startup, size          start-up cost and retained memory; size of the generated code
//   same                   expressions for which the two engines match differently
//   righttoleft <file>     the generated file of hostile: a remedy for the expressions that end in \z
switch (args)
{
	case ["inventory"]:
		foreach (PatternEntry entry in BuiltInPatterns.All)
		{
			Console.WriteLine($"{entry.Name}\t{entry.Options}\t{entry.Pattern.ReplaceLineEndings("\\n")}");
		}

		Console.WriteLine($"count\t{BuiltInPatterns.All.Count}");
		break;
	case ["emit", string path]:
		GeneratedSourceWriter.Write(path, BuiltInPatterns.All);
		break;
	case ["match", string path]:
		Survey.Match(path);
		break;
	case ["hostile", string engine, string path]:
		HostileSearch.Run(Enum.Parse<Engine>(engine, ignoreCase: true), path);
		break;
	case ["same"]:
		Survey.Same();
		break;
	case ["startup"]:
		StartupProbe.Run();
		break;
	case ["startup-child", string engine, string path]:
		StartupProbe.Child(Enum.Parse<Engine>(engine), path);
		break;
	case ["size"]:
		StartupProbe.Size();
		break;
	case ["righttoleft", string path]:
		RightToLeft.Run(path);
		break;
	default:
		BenchmarkSwitcher.FromAssembly(typeof(SessionPatternBenchmarks).Assembly).Run(args);
		break;
}
