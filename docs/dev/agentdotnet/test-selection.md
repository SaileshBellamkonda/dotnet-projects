# AgentDotNet test selection

Which test projects `AffectedTestSelector` picks for a change. The selection is conservative: what cannot be known widens
it, and every selected project carries the rule that selected it. CI keeps running the full suite.

## Rules

The rules apply in this order.

| Change | Selected |
|--------|----------|
| No changed file | Nothing |
| A project cannot be loaded, or a package is not restored | Every test project |
| `Directory.*.props`, `Directory.*.targets`, `global.json`, `.editorconfig` | Every test project |
| A file that no project owns and that is not irrelevant | Every test project |
| A file of a project | The test projects that are that project or reference it, directly or through others |
| A declared input | The same, starting from the declaring project |
| Any change | The test projects that declare that they always run |

"Every test project" includes the projects that cannot be told apart from one: those that cannot be loaded, and those
that are not restored or depend on one that is not, unless they set `IsTestProject` to `false`.

## Owned files

A project owns its project file, the files it imports from inside the workspace and its items of these types: `Compile`,
`Content`, `None`, `EmbeddedResource`, `AdditionalFiles`, `Protobuf`, `UpToDateCheckInput`, `ApplicationDefinition`,
`Page`, `Resource` and `SplashScreen`. A deleted file that matches the glob of such an item counts too. Other generator
inputs are declared with `AgentDotNetInput`, as are files that a listed input reads, such as an imported `.proto` file
that is not itself a `Protobuf` item.

## Irrelevant files

By default `**/*.md`, `.github/**`, `.vscode/**`, `**/.gitignore` and `**/.gitattributes` select no test.
`ExecutionSettings.IrrelevantFiles` replaces the list. Such a file still counts when a project compiles it, embeds it or
copies it to its output, when it is an item of another listed type than `Content` or `None`, and when a project declares
it as input.

## Declaring inputs

A project that reads files it does not reference declares them. The value is an MSBuild glob relative to the project
folder, and a deleted file that matches it counts too.

```xml
<ItemGroup>
	<AgentDotNetInput Include="..\..\database\postgresql\**\*" />
</ItemGroup>
```

A test project can declare that it runs for every change, which suits tests that scan the whole source tree.

```xml
<PropertyGroup>
	<AgentDotNetAlwaysRun>true</AgentDotNetAlwaysRun>
</PropertyGroup>
```

A declaration only adds to the selection. A declared file that no project owns still selects every test project, unless
it is irrelevant.

## Coverage map

The rules above pick projects. A coverage map can then leave out test classes of a picked project that the change is
known not to reach. `--build-map` records it: one run that lists the classes, then one coverage run for each class, one
after the other, because a coverage run rewrites assemblies on disk. Maps are kept below `obj/agentdotnet` of the
workspace, one for each test project and configuration.

Only classes that the map proves unrelated are left out, with `--filter-not-class`, so a class it does not know runs. The
whole project runs when:

- there is no map, or the project cannot be mapped (not xUnit v3, or without `Microsoft.Testing.Extensions.CodeCoverage`);
- a file of the project or of what it references differs from the map and is not part of the change;
- a changed file reaching the project is not in the map, is of the test project itself or is a declared input;
- a changed file belongs to a project that runs at build time, such as a source generator or an analyzer, or to what it
  references;
- a changed C# file differs from its content at the base of the change (`--base`, else `HEAD`), or from the map, in more
  than member bodies and comments, has `#if` code, or keeps members out of coverage;
- another file of the changed file's project keeps members out of coverage for it: an attribute on a part of a partial
  type, on the assembly or module, or under an alias;
- the selection was widened to every test project, or the project sets `AgentDotNetAlwaysRun`.

A map can be built with the change already in place, so declarations are always compared with the base too. A project
runs at build time when it is referenced with `OutputItemType` or `ReferenceOutputAssembly="false"`, or sets
`IsRoslynComponent`.

A class always runs when its mapping run failed or skipped a test, covered no file outside the test project, or executed
a file that starts a process, fills a container image or mount, or loads or enumerates the types of an assembly. Code in
a child process or a container is not covered, so a project whose child processes and containers run no code of the
workspace, such as a wrapper of a container engine command line, can say so; its files then do not count:

```xml
<PropertyGroup>
	<AgentDotNetChildrenRunNoWorkspaceCode>true</AgentDotNetChildrenRunNoWorkspaceCode>
</PropertyGroup>
```

What the map cannot see stays a risk, so CI keeps running the full suite: a process started inside a package, reflection
through a container or a serializer, files read from disk without an `AgentDotNetInput`, a generator or build tool that
is not a project reference, and coverage attributes that a generator adds to a partial type. A collection or assembly
fixture starts whenever one of its classes runs, and an assembly fixture on every run.
