# GoldBull.AgentDotNet.Execution

Runs builds and tests, reads their diagnostics and selects the tests that a change affects.

This package is in development. So far it makes a build write a SARIF 2.1 error log per project, reads those logs and the errors of a build log, and turns
them into a compact report with secrets redacted.

A coverage map, recorded with one coverage run per test class, leaves out the test classes of a selected project that a
change is known not to reach.

`InitService` adds the analyzer reference to chosen projects and, on request, writes a Claude Code Stop hook and a skill.

`ApiCheck` compares the public API of the changed libraries with a baseline ref, using the `apicompat` local tool. `MutantCheck`
runs the `dotnet-stryker` local tool on the changed files and lists the surviving mutants.
