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
```

`--schema <name>` limits a command to one schema and the schemas it depends on. `goldbull-db --help` lists the options
and the exit codes.

The role that runs the tool needs the same privileges as a role that runs the scripts by hand, and the tool grants nothing
to your application. See [Database setup](https://saileshbellamkonda.github.io/dotnet-projects/database-setup.html).
