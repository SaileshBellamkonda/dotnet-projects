# GoldBull.Workflow.Steps.Entra

Workflow steps for Microsoft Entra ID over Microsoft Graph: `Entra/GetUser`, `FindUsers`, `CreateUser`, `UpdateUser`,
`SetAccountEnabled`, `AddGroupMember`, `RemoveGroupMember` and `RevokeSignInSessions`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Entra
```

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<EntraStepOptions>(options => options.AllowedUserDomains.Add("example.com"));
builder.Services.AddWorkflowWorker(worker => worker.AddEntraSteps());
```

## Before you use it

Every step is refused until a domain is allowed, and every write until it is enabled. Run the steps on a dedicated worker,
with an application that has no more Graph permissions than the workflows need.

## Guide

[Managing LDAP and Entra ID directories](https://saileshbellamkonda.github.io/dotnet-projects/workflow/directory.html)
