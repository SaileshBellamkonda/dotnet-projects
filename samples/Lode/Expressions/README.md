# Lode full profile sample

Evaluates `main.lode` under the full profile: `let`, computed values, a comprehension, `t"..."` strings, an import and a
host function. Nothing outside the document is reachable unless the program provides it:

- the host function reads a fixed table, not the process environment;
- `FolderImportResolver` reads only plain files that lie directly in one folder. A resolver of your own must follow the
  resolving rules of the Lode guide, chapter "Profiles and safety".

It then evaluates the same document with a low step limit, and a document that imports from outside the folder.

```bash
dotnet run --project samples/Lode/Expressions
```

Sample output:

```text
== main.lode, evaluated
environment: "prod"
owner: "nobody"
...
timeout: 30s
== the same document with a limit of 20 expression steps
main.lode:6:13 GBLD0016 evaluation took more than 20 steps
== an import from outside the folder
inline.lode:2:8 GBLD0413 import ../outside.lode is blocked by policy
```
