# GoldBull.Workflow.Steps.Rest

Runs a REST API that a JSON connector document describes. The document lists the operations of one service: method,
path, arguments, headers, paging and what each response status means. The base address and the credentials are not part
of it; they come from a named connection.

This version reads and checks connector documents and collects them on a worker. It does not register workflow steps
yet.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Rest
```

## Usage

Embed the document in your assembly and add it to the worker:

```json
{
  "format": 1,
  "name": "crm",
  "version": 1,
  "connectionType": "http",
  "operations": {
    "get-customer": {
      "method": "GET",
      "path": "v1/customers/{id}",
      "input": {
        "type": "object",
        "properties": { "id": { "type": "string" } },
        "required": [ "id" ]
      },
      "errors": { "404": { "outcome": "empty" } }
    }
  }
}
```

```csharp
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Rest;

builder.Services.AddWorkflowWorker(worker => worker.AddRestConnector(typeof(Program).Assembly, "MyApp.crm.json"));
```

`AddRestConnector` also takes a `RestConnectorDefinition` that you build in code, and
`RestConnectorDefinition.Load(stream)` reads one without a worker.

A definition is checked when it is added. A document with an unknown or repeated member, an unsafe path, a header or a
literal that looks like a credential, or a limit that is out of range throws `RestConnectorDefinitionException`, so the
host does not start. The message names the operation and the member and does not repeat the value. The check for
secrets is a guard against mistakes and not a proof: keep credentials in the connection.
