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
