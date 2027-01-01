# GoldBull.Dashboards.Abstractions

The contracts of the dashboards: the versioned JSON definition of a dashboard, `IDashboardCatalog` that the screens
call, `IDashboardStore` that a storage provider implements, and `IDashboardAuthorizer`.

- A definition holds no markup, styles or addresses. Unknown widget kinds and properties survive load and save.
- The catalog acts for the signed-in user; no operation lets the caller name a user.
- A dashboard a user may not see is answered as if it did not exist.

## Install

```bash
dotnet add package GoldBull.Dashboards.Abstractions
```
