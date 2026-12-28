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

- A command takes arguments only with `AllowArguments`, and `ArgumentPattern` has to match each one as a whole. Free
  arguments of some programs amount to running code, and a pattern that allows a leading `-` allows options.
- A program gets the variables named in `InheritedEnvironment` and those of the request that the command names in
  `AllowedEnvironment`, and no other. A request value wins over an inherited one. Windows programs usually need
  `SystemRoot`.
- `IdempotencyKey` arrives as `GB_IDEMPOTENCY_KEY`. A step that runs again starts the program again, so a program with
  an effect should check the key.
- A working folder has to lie below one of `AllowedWorkingRoots`. A request without one runs the program in the folder
  that holds it, not in the current folder of the worker.
- `Timeout` must not exceed `MaxTimeout`. A program that runs past its time is ended and fails the step.
- A failure names the command and the exit code, never an argument, a variable or an output. The result holds both
  outputs, cut at `MaxOutputLength`, and the workflow history keeps it.

## Keep programs and folders safe

Keep program files and working folders out of every folder that a step or another user can write to. A program that lies
below a working root, directly or through a link, is refused. This is a check of paths, not a sandbox: someone who can
write to the folder of a program, or to a working folder between the check and the start, can still replace what runs.

## Guide

[Running programs from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/script.html)
