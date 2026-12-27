# GoldBull.Workflow.Steps.Transform

Workflow steps that work on CSV, XML and JSON data: `Transform/Parse`, `Transform/Format`, `Transform/Convert`,
`Transform/Map` and `Transform/Template`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Transform
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Transform;

builder.Services.Configure<TransformStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddTransformSteps());
```

`AllowedRoots` holds the folders that the steps may read from and write to. With none, every local path is refused.
`MaxInputBytes` (1,048,576) limits what a step reads and `MaxOutputBytes` (262,144) what it returns or writes.
