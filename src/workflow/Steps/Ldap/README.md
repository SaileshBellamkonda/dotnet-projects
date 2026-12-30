# GoldBull.Workflow.Steps.Ldap

Workflow steps for LDAP and Active Directory: `Ldap/Search`, `GetEntry`, `CreateEntry`, `SetAttributes`,
`AddGroupMember`, `RemoveGroupMember`, `EnableUser`, `DisableUser` and `Move`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Ldap
```

On Linux and macOS the worker needs the system library `libldap`.

## Usage

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<LdapStepOptions>(options => options.AllowedBaseDns.Add("ou=people,dc=example,dc=com"));
builder.Services.AddWorkflowWorker(worker => worker.AddLdapSteps());
```

## Before you use it

Every step is refused until a tree is allowed, and every write until it is enabled. Run the steps on a dedicated worker,
with a bind account that may do no more than the workflows need.

## Guide

[Managing LDAP and Entra ID directories](https://saileshbellamkonda.github.io/dotnet-projects/workflow/directory.html)
