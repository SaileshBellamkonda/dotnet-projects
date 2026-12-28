# GoldBull.Workflow.Steps.Files

Workflow steps that work on files of the worker: `Files/Read`, `Files/Write`, `Files/Copy`, `Files/Move`,
`Files/Delete`, `Files/List`, `Files/Hash`, `Files/Archive` and `Files/Extract`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Files
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Files;

builder.Services.Configure<FileStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddFilesSteps());
```

`AllowedRoots` holds the folders that the steps may read and change, `ReadOnlyRoots` those they may only read. With
neither, every path is refused. Files are local to a worker: a later step sees them only when it runs on the same worker
or the folder is shared.
