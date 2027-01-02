# GoldBull.Workflow.Steps.AzureBlob

Workflow steps `AzureBlob/Put`, `AzureBlob/Get`, `AzureBlob/List`, `AzureBlob/Delete` and `AzureBlob/SignedLink` for
Azure Blob Storage. Connections of type `azure-storage` hold the address and the credentials of a storage account.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.AzureBlob
```

## Usage

```csharp
using GoldBull.Workflow.Steps.AzureBlob;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddAzureBlobSteps());

// Empty by default, which refuses every call. A list needs an entry that ends in '*'.
builder.Services.Configure<AzureBlobStepOptions>(options => options.AllowedDestinations.Add("reports/2026/*"));
```

```json
{
  "Connections": {
    "archive": {
      "Type": "azure-storage",
      "ConnectionString": "secret:env:ARCHIVE_STORAGE_CONNECTION_STRING"
    }
  }
}
```

A signed link is kept in the workflow history in clear. The
[object storage guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/object-storage.html) describes the
settings, the allow list, signed links and the limits.
