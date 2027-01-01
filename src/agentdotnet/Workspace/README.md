# GoldBull.AgentDotNet.Workspace

Loads a C# solution and answers questions about symbols, references and the impact of a change.

This package is in development. So far `SolutionLoader` opens a solution, solution filter or project and
`LoadedWorkspace` says which projects are missing or only partly loaded. `SymbolSearch` finds types and members by name
and lists where they are used, calls through interfaces and base members included.

- Register the installed MSBuild with `MSBuildLocator` once, before the first load.
- Restore the projects first, and build the analyzer and generator projects that are used by reference.
- Loading runs targets of the loaded repository, so load only code that may be built.
