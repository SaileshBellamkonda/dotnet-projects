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

A request names a command, never a program, and no shell is used. A command takes arguments only with `AllowArguments`,
and `ArgumentPattern` limits them; free arguments of some programs amount to running code. A program inherits only the
variables named in `InheritedEnvironment`. Keep program files and working folders out of every folder a step can write to.
