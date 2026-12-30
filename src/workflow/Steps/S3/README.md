# GoldBull.Workflow.Steps.S3

Workflow steps `S3/Put`, `S3/Get`, `S3/List`, `S3/Delete` and `S3/SignedLink` for Amazon S3 and S3 compatible stores.
Connections of type `s3` hold the address and the credentials of a store.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.S3
```

## Usage

```csharp
using GoldBull.Workflow.Steps.S3;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddS3Steps());

// Empty by default, which refuses every call. A list needs an entry that ends in '*'.
builder.Services.Configure<S3StepOptions>(options => options.AllowedDestinations.Add("reports/2026/*"));
```

```json
{
  "Connections": {
    "reports": {
      "Type": "s3",
      "Region": "eu-central-1",
      "Auth": {
        "AccessKeyId": "secret:env:S3_ACCESS_KEY_ID",
        "SecretAccessKey": "secret:env:S3_SECRET_ACCESS_KEY"
      }
    }
  }
}
```

A signed link is kept in the workflow history in clear. The
[object storage guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/object-storage.html) describes the
settings, the allow list, signed links and the limits.
