# GoldBull.AgentDotNet.Workspace

Loads a C# solution and answers questions about symbols, references and the impact of a change.

This package is in development. So far `SolutionLoader` opens a solution, solution filter or project and
`LoadedWorkspace` says which projects are missing or only partly loaded. `SymbolSearch` finds types and members by name
and lists where they are used, calls through interfaces and base members included. `ImpactAnalyzer` says which members,
projects and test projects a change of a symbol can reach; uses by reflection or by name are not seen. `ImpactService`
loads, picks the symbol of a name and returns the capped report the `agentdotnet impact` command writes.
`RefactoringService` previews a rename or a change of a method's parameters and writes it on request.

- Give the loader the workspace root. Paths outside it are refused, and results list no file outside it.
- Register the installed MSBuild with `MSBuildLocator` once, before the first load.
- Restore the projects first, and build the analyzer and generator projects that are used by reference. A report says
  with which command.
- Loading runs targets of the loaded repository, so load only code that may be built.
