# GoldBull.Workflow.Steps.PowerShell

A workflow step that runs configured PowerShell scripts: `PowerShell/Invoke`, on the worker, over SSH or over WinRM.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.PowerShell
```

The operator installs `pwsh`. SSH targets need `pwsh` 7.3 or later and `ssh` on the worker.

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<PowerShellStepOptions>(options =>
{
    options.PwshPath = "/usr/bin/pwsh";
    options.ScriptRoot = "/opt/workflow/scripts";
    options.Scripts["report"] = new PowerShellScriptOptions { File = "report.ps1", AllowLocal = true };
});
builder.Services.AddWorkflowWorker(worker => worker.AddPowerShellSteps());
```

## Before you use it

Nothing runs until it is listed. Run the step on a dedicated worker: script files are trusted code, parameters not marked
as secret are visible in the workflow history, and so is what a script writes.

## Guide

[Running PowerShell from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/powershell.html)
