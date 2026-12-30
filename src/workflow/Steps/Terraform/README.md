# GoldBull.Workflow.Steps.Terraform

Workflow steps for Terraform and OpenTofu: `Terraform/Plan`, `Terraform/Apply` and `Terraform/Output`. A workflow plans a
configured workspace, gets an approval and applies exactly the approved plan.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Terraform
```

The operator installs `terraform` or `tofu` on the worker.

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<TerraformStepOptions>(options =>
{
    options.BinaryPath = "/usr/bin/tofu";
    options.WorkspaceRoot = "/opt/workflow/infrastructure";
    options.PlanDirectory = "/var/lib/workflow/plans";
    options.Workspaces["network"] = new TerraformWorkspaceOptions { Directory = "network" };
});
builder.Services.AddWorkflowWorker(worker => worker.AddTerraformSteps());
```

## Before you use it

Nothing is applied until `AllowApply` is set, and nothing is removed until `AllowDestroy` is set. Run the steps on a
dedicated worker: configurations and providers are code, saved plans hold secrets, and variables a request passes are
visible in the workflow history.

## Guide

[Running Terraform and OpenTofu from a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/terraform.html)
