# GoldBull.Workflow.Steps.Container

A workflow step, `Container/Run`, that runs an allowed container image with fixed limits and returns its exit code and
logs.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Container
```

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<ContainerStepOptions>(options =>
    options.AllowedImages.Add(new ContainerImageOptions { Image = "registry.example.com/tools/report:1.4" }));
builder.Services.AddWorkflowWorker(worker => worker.AddContainerSteps());
```

## Before you use it

Access to the socket of a container engine is root access to its host. Run the step on a dedicated worker, which needs
the `docker` command line.

## Guide

[Running containers](https://saileshbellamkonda.github.io/dotnet-projects/workflow/container.html)
