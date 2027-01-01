# Lode and JSON converter sample

A command-line tool over the Lode converter and writers. With no arguments it runs a demo on `demo.json` and
`demo.lode`.

| Command | Does |
|---|---|
| `to-lode <file.json>` | converts JSON to Lode; a string stays a string, no type is guessed |
| `to-json <file.lode>` | converts Lode data to JSON; a user tag has no JSON form and is an error |
| `format <file.lode> [--compact] [--sorted]` | writes a canonical form; comments are dropped |

The exit code is 0, 1 for an input that cannot be read or converted, and 2 for a wrong command line. With
`dotnet run`, put `--` before the command. A relative file path is read from the working directory, so from the
repository root: `-- format samples/Lode/JsonConverter/demo.lode --compact`.

```bash
dotnet run --project samples/Lode/JsonConverter
```

Sample output:

```text
== to-lode demo.json
name: "orders-api"
ratio: 19.90
...
== format demo.lode --compact --sorted
key:b"c2FtcGxl";service:{name:"orders-api";ports:[8080,8443]};startsAt:2027-01-01T09:00:00Z;timeout:1min30s
```
