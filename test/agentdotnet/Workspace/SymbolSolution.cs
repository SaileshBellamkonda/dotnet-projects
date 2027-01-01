// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// One loaded solution for the symbol tests: <c>App</c> implements and calls what <c>Lib</c> declares.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "A class fixture of a public test class is public.")]
public sealed class SymbolSolution : IAsyncLifetime
{
	private readonly TemporarySolution _temporary = new();

	private LoadedWorkspace? _loaded;

	internal SymbolSearch Search { get; private set; } = null!;

	internal string Root => _temporary.Root;

	internal string Use { get; private set; } = "";

	public ValueTask DisposeAsync()
	{
		_loaded?.Dispose();
		_temporary.Dispose();
		return ValueTask.CompletedTask;
	}

	public async ValueTask InitializeAsync()
	{
		_temporary.AddProject("Lib");
		_temporary.Write("Lib/IRunner.cs", "namespace Lib;\n\npublic interface IRunner\n{\n\tvoid Run();\n\n\tvoid Run(int times);\n}\n");
		_temporary.Write("Lib/RunnerBase.cs", "namespace Lib;\n\npublic class RunnerBase\n{\n\tpublic virtual void Stop() { }\n}\n");
		_temporary.Write("Lib/PartOne.cs", "namespace Lib;\n\npublic partial class Parts;\n");
		_temporary.Write("Lib/PartTwo.cs", "namespace Lib;\n\npublic partial class Parts;\n");
		string app = _temporary.AddProject("App", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		_temporary.Write("App/Runner.cs", """
			namespace App;

			public sealed class Runner : Lib.RunnerBase, Lib.IRunner
			{
				public void Run() { }

				public void Run(int times) { }

				public override void Stop() { }
			}
			""");

		// The tests name the lines of the calls.
		Use = _temporary.Write("App/Use.cs", """
			namespace App;

			public static class Use
			{
				public static void Go(Lib.IRunner runner, Lib.RunnerBase other)
				{
					runner.Run();
					new Runner().Run(2);
					other.Stop();
				}
			}
			""");
		await _temporary.RestoreAsync(app, CancellationToken.None).ConfigureAwait(true);
		_loaded = await new SolutionLoader(_temporary.Root)
			.LoadAsync(_temporary.AddSolution("App", "Lib"))
			.ConfigureAwait(true);
		Search = new SymbolSearch(_loaded);
	}
}
