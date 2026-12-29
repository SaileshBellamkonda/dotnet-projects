# GoldBull.Workflow.Steps.Script

A workflow step that runs configured programs of the worker: `Script/Run`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Script
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Script;

builder.Services.Configure<ScriptStepOptions>(options =>
    options.Commands["report"] = new ScriptCommandOptions { FileName = "/opt/tools/report" });
builder.Services.AddWorkflowWorker(worker => worker.AddScriptSteps());
```

## What a request may do

A request names a command, never a program, and no shell is used.

- A command takes arguments only with `AllowArguments`, and `ArgumentPattern` has to match each one as a whole. All
  arguments of a request share one second for that check. Free arguments of some programs amount to running code, and a
  pattern that allows a leading `-` allows options.
- On Windows, some programs turn full-width and other look-alike characters into quotes or dashes. Name the ASCII
  characters a pattern allows instead of using `\w` or `\d`.
- A command takes standard input only with `AllowStandardInput`, which is off by default. A shell or an interpreter runs
  what it reads there when it gets no script file.
- A program gets the variables named in `InheritedEnvironment` and those of the request that the command names in
  `AllowedEnvironment`, and no other. A request value wins over an inherited one. Windows programs usually need
  `SystemRoot`. The host does not start when `AllowedEnvironment` holds `BASH_ENV`, `LD_*` or `DYLD_*`, and logs a
  warning for names such as `PATH` or `NODE_OPTIONS`.
- `IdempotencyKey` arrives as `GB_IDEMPOTENCY_KEY`. A step that runs again starts the program again, so a program with
  an effect should check the key.
- A working folder has to lie below one of `AllowedWorkingRoots`. A request without one runs the program in the folder
  that holds it, not in the current folder of the worker.
- `Timeout` must not exceed `MaxTimeout`. A program that runs past its time is ended and fails the step. A program that
  the system refuses to kill, as one that changed to another user, fails the step with a message that it may still run.
- A background process that a program leaves behind when it ends by itself runs on after the step.
- A failure names the command and the exit code, never an argument, a variable or an output. The result holds both
  outputs, cut at `MaxOutputLength`, and the workflow history keeps it.
- The history keeps the request too, with its arguments, variables and standard input. Never pass a secret this way.

## Keep programs and folders safe

Keep program files and working folders out of every folder that a step or another user can write to. A program, or a
fixed argument that is a fully qualified path, that lies below a working root, directly or through a link, is refused.
Relative script or module names are not checked and are looked up in the working folder, so do not let a request choose
the folder of such a command. This is a check of paths, not a sandbox: someone who can write to the folder of a program,
or to a working folder between the check and the start, can still replace what runs.

## Guide

[Running programs from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/script.html)
