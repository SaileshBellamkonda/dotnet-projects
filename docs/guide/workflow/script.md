# Running programs from a workflow

> **Scope**: the `Script/Run` step of `GoldBull.Workflow.Steps.Script`, which runs a configured program of the worker
> without a shell.

## 1. Set up

```bash
dotnet add package GoldBull.Workflow.Steps.Script
```

```csharp
builder.Services.Configure<ScriptStepOptions>(options =>
{
    options.Commands["report"] = new ScriptCommandOptions
    {
        FileName = "/opt/tools/report",
        AllowArguments = true,
        ArgumentPattern = "[A-Za-z0-9][A-Za-z0-9_-]{0,63}",
    };
});
builder.Services.AddWorkflowWorker(worker => worker.AddScriptSteps());
```

`AddScriptSteps` takes an optional key. With `AddScriptSteps("tools")` the options have the name `tools`, the step runs
as `tools/Script/Run`, and a workflow calls `context.CreateClient<IScriptSteps>("tools")`.

```csharp
IScriptSteps script = context.CreateClient<IScriptSteps>();

ScriptRunResultV1 result = await script.RunV1Async(new ScriptRunRequestV1("report", ["north"])
{
    IdempotencyKey = "report-2026-04-north",
});
```

## 2. Configure commands

A request names a command in `Commands`, never a program. Names are case-sensitive. With no command, every request is
refused. No shell is used: each argument reaches the program as one argument.

| `ScriptCommandOptions` | Default | Meaning |
|---|---|---|
| `FileName` | none | The program, as an absolute path |
| `FixedArguments` | empty | Arguments that every run passes first |
| `AllowArguments` | `false` | Whether a request may add arguments |
| `ArgumentPattern` | none | A regular expression that each added argument has to match as a whole |
| `AllowedEnvironment` | empty | Names of the variables that a request may set |

The host does not start when `FileName` is not absolute or is a batch file (`.bat`, `.cmd`), or when `ArgumentPattern`
is not a regular expression. It does not check that the program exists.

### Argument pattern

The pattern has to match the whole argument, so `^` and `$` are not needed, and a trailing line break does not slip past.
It is case-sensitive, and a check that takes longer than one second refuses the argument. Without a pattern, a command
with `AllowArguments` takes any argument. The pattern does not apply to `FixedArguments`, to variables or to
`StandardInput`.

## 3. What a request can do to the worker

> [!WARNING]
> A command that takes free input can amount to code execution on the worker. The step limits which program starts, not
> what that program does with what it receives.

- Every command accepts `StandardInput`, also without `AllowArguments`, and no setting turns it off. A shell or an
  interpreter such as `sh`, `pwsh`, `python` or `node` runs what it reads there when it gets no script file. Do not
  configure one without a fixed script.
- Many programs have options that run other programs or write any file. A pattern that allows a leading `-` allows
  options, so start the pattern with a class without `-`, as in the example, or end `FixedArguments` with `--` when the
  program supports it.
- Some variables make a program load other code, for example `PATH`, `LD_PRELOAD`, `BASH_ENV`, `PYTHONPATH` or
  `NODE_OPTIONS`. Do not list them in `AllowedEnvironment`.
- An argument that names a file is not confined to any folder.

The program runs as the account of the worker, with its files and network. The step is not a sandbox. Allow only what
the workflow authors, and whatever data reaches their workflows, may do with that account.

## 4. Where programs and working folders belong

> [!IMPORTANT]
> Keep every program file, every script it is given and every working folder outside each folder that any step can write
> to.

That includes the `AllowedRoots` of the [Files](files.md) and [Transform](transform.md) steps and the
`AllowedLocalRoots` of the SSH file transfer. A step that writes there could replace the program, or put a library or a
configuration file where the program loads it from. A file that `Files/Write` replaces keeps its permissions, so an
executable stays executable.

The Script step cannot check this. It does not know the roots of the other step libraries. It refuses only a program that
lies below one of its own `AllowedWorkingRoots`, directly or through a link. It does not check a script named in
`FixedArguments`.

These stay open:

- Someone who can write to the folder of a program, or to a working folder between the check and the start, can replace
  what runs.
- A hard link to a program, placed where it can be written, changes the program.
- The libraries and configuration that a program loads are not checked.

### Working folder

A request without `WorkingDirectory` runs the program in the folder that holds it, not in the current folder of the
worker. A request with one has to name an existing folder below `ScriptStepOptions.AllowedWorkingRoots`, also after
symbolic links are followed. That list is empty by default, which refuses every working folder of a request.

## 5. Environment

A program inherits nothing by default. It gets:

- the variables of the worker named in `ScriptStepOptions.InheritedEnvironment`, when they are set,
- the variables of the request that the command names in `AllowedEnvironment`, which win over inherited ones. The names
  are compared case-sensitively,
- `GB_IDEMPOTENCY_KEY`, when the request has an `IdempotencyKey`. Neither the request nor the worker can set it another
  way.

A program may need variables such as `SystemRoot` on Windows, or `HOME` and `PATH` on Unix; name them in
`InheritedEnvironment`.

The request is kept in the workflow history, with its arguments, variables and standard input. Put no secret in it. Hand
a secret to a program through an inherited variable or a file that the program reads.

## 6. Timeouts and exit codes

| `ScriptStepOptions` | Default | Meaning |
|---|---|---|
| `DefaultTimeout` | 5 minutes | The time of a run whose request gives none |
| `MaxTimeout` | 1 hour | The longest time a request may ask for |
| `MaxOutputLength` | 65,536 | The characters kept of each of the two outputs |

A `Timeout` of zero or less, or above `MaxTimeout`, is refused. A program that runs past its time is killed, with the
processes it started, and the step fails. A process that detached itself from the program can survive. Canceling the step
ends the program the same way.

`SuccessExitCodes` is `[0]` by default. Another exit code fails the step unless `FailOnExitCode` is `false`, and then the
workflow reads `ExitCode` itself.

```csharp
new ScriptRunRequestV1("compare", ["before", "after"], Timeout: TimeSpan.FromMinutes(1))
{
    SuccessExitCodes = [0, 1],
}
```

## 7. Output

The result holds `ExitCode`, `StandardOutput`, `StandardError`, `Truncated` and `Duration`. Both outputs are decoded as
UTF-8. Each keeps its first `MaxOutputLength` characters, and the rest is read and dropped. `Truncated` is `true` when an
output was cut, or could not be read to its end because a process left behind kept it open. The outputs are kept in the
workflow history, so a program must not print secrets.

## 8. Failures and retries

A refused request, a program that cannot be started, a timeout and a failing exit code fail the step with a
`StepFailureException`. The message names the command and, where it applies, the exit code. It never holds an argument, a
variable, the standard input or an output. A failed step returns no output: set `FailOnExitCode` to `false` when the
workflow needs the error text.

The step does not retry on its own. A workflow retry, such as `CreateRetryableClient`, starts the program again, and a
worker that stops in the middle of a step can also run it a second time. A run that failed or timed out may already have
had its effect. Give a program with an effect an `IdempotencyKey` and let it check `GB_IDEMPOTENCY_KEY`. A retry also
repeats refusals, so use the `ShouldRetry` predicate of the
[retry policy](authoring-guide-retries-entities-and-registration.md) when that matters.

A program and the files it writes are local to the worker that runs the step.
