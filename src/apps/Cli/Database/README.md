# GoldBull.Apps.Cli.Database

The `goldbull-db` command-line tool deploys the GoldBull PostgreSQL schema scripts. It runs the scripts that a database
does not have yet, in the order their requirements give. Each script has its own transaction, except that a script which
breaks another schema shares one with its repair.

## Install

```bash
dotnet tool install --global GoldBull.Apps.Cli.Database
```

The command is `goldbull-db`.

## Usage

Set the connection string in `GOLDBULL_DB_CONNECTION`. It can also be passed with `--connection`, but then the password is
visible on the process list.

```bash
export GOLDBULL_DB_CONNECTION='Host=localhost;Database=goldbull;Username=deployer;Password=...'

goldbull-db status   # installed and available version of each schema
goldbull-db plan     # scripts that apply would run; changes nothing
goldbull-db apply    # run the pending scripts and stop at the first failure
goldbull-db apply --replay   # also for a schema that a later change broke before it was installed
goldbull-db index-logs       # build the log search indexes that a script left to build
goldbull-db verify-logs --public-key checkpoints.pem --published checkpoints.jsonl   # check the log entries
```

For a server on another machine, add `SSL Mode=VerifyFull` to the connection string, because the Npgsql default can fall
back to plain text and does not check the server certificate.

`--schema <name>` limits a command to that schema and the schemas it depends on; repeat it for more than one.
`goldbull-db --help` lists the options and the exit codes. `--replay` works with `plan` and `apply`, and an accepted
replay can still leave a function that fails when it is called.

`index-logs` builds, one partition at a time and while entries are written, the indexes of `logging.logs` that a script
could not build on a large table. It can be stopped and run again, `--dry-run` only lists its work, and it needs a login
that owns the table. See
[the search upgrade](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html#logging-script-00002-search).

The role that runs the tool needs the same privileges as a role that runs the scripts by hand, and the tool grants nothing
to your application. See [Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html).

`verify-logs` compares the log entries with their signed checkpoints and changes nothing. It ends with 3 when something
was altered, removed or added, and with 4 when nothing was but not all of it can be proven.
