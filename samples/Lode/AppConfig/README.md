# Lode typed settings sample

Loads `settings.lode` into C# records with the metadata that the Lode source generator writes, so no reflection is used.
It shows durations, bytes, timestamps, dates, enums and defaults. Two broken files show what a bad file gives: the
diagnostic code, line and column, not an exception.

```bash
dotnet run --project samples/Lode/AppConfig
```

Sample output:

```text
== settings.lode
service        orders-api (Production)
timeout        00:01:30
starts at      2027-01-01 09:00 +01:00
...
== broken-syntax.lode
broken-syntax.lode:4:8 GBLD0102 string is not terminated
== broken-values.lode
broken-values.lode:3:1 GBLD0505 field maintenanceDay is required
broken-values.lode:4:8 GBLD0308 value does not fit DeploymentStage
broken-values.lode:5:17 GBLD0308 value does not fit TimeSpan
broken-values.lode:8:1 GBLD0506 unknown field retries
```
