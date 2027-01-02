# LogMgmt: signed checkpoints

Signed checkpoints make a later change of stored log entries visible, also a change by someone who owns the database.

## 1. How it works

The checkpoint service seals each window of arrival time, 15 minutes by default, once it has been closed for the grace
period. A checkpoint holds, for each month with rows that arrived in the window, the number of rows and their SHA-256. It
names the hash of the checkpoint before it and is signed with a key that the host holds. The first checkpoint covers
everything that is older. An entry can be changed unnoticed until its window is sealed.

## 2. Setting up

1. Run [logging script 00005](../database-setup.md#logging-script-00005-checkpoints) and, when it left the arrival time
   index to build, `goldbull-db index-logs`.
2. Make an ECDSA P-384 key and keep the private key where the host can read it and the database cannot:

   ```bash
   openssl ecparam -name secp384r1 -genkey -noout -out checkpoints.key
   openssl ec -in checkpoints.key -pubout -out checkpoints.pem
   ```

3. Register the signer, a publisher and the service:

   ```csharp
   using ECDsa key = ECDsa.Create();
   key.ImportFromPem(await File.ReadAllTextAsync(keyPath));

   builder.Services.AddSingleton<ILogCheckpointSigner>(new EcdsaLogCheckpointSigner(key));
   builder.Services.AddSingleton<ILogCheckpointPublisher>(new FileLogCheckpointPublisher(publishedPath));
   builder.Services.AddLogManagementPostgreSqlCheckpoints("logging");
   ```

| Option | Default | Meaning |
|---|---|---|
| `WindowLength` | 15 minutes | Length of a window, from 1 minute to 1 day |
| `GracePeriod` | 15 minutes | How long after its end a window is sealed, at most 1 day |
| `Interval` | 1 minute | Time between runs |

An entry written by a transaction that runs longer than the grace period arrives in a window that is already sealed, and
verification reports it as added. Make the grace period longer than your longest write.

## 3. Publishing

Publish the checkpoints to a place that someone who can change the database cannot change. The file publisher appends one
line of JSON for each checkpoint; write your own `ILogCheckpointPublisher` for another place. The service stops sealing
when the newest published checkpoint is not the one in the database.

## 4. Verifying

```bash
goldbull-db verify-logs --public-key checkpoints.pem --published checkpoints.jsonl
```

The login needs `SELECT` on `logging.logs`, `logging.checkpoints`, `logging.exports` and any detached month, and `EXECUTE`
on `logging.fn_list_partition_history`. The command changes nothing.

| Exit code | Meaning |
|---|---|
| 0 | Everything that is sealed is intact; dropped months were fully covered |
| 1 | The database failed |
| 2 | Usage error, or a key or the published file cannot be used |
| 3 | Rows or checkpoints were altered, removed or added |
| 4 | Nothing is altered, but a key is not trusted or a month was dropped without full coverage |

Each finding names the checkpoint and the month. For a dropped month, the recorded exports of that time are listed.

## 5. Keys

The database never holds a key, and the verifier trusts only the public keys that you give it. When you change the key,
keep every earlier public key and give them all with `--public-key`. A leaked private key lets its holder rewrite the
chain it signed: change the key, stop trusting the old public key, and compare with copies published before the leak.

## 6. Retention

Before the [retention service](retention.md) drops a month, it records in the chain how many of its rows the checkpoints
covered. With `RequireCheckpointBeforeDrop` it keeps a month until all rows are covered and unchanged; a checkpoint
service that stands still then keeps the months too.

## 7. What a checkpoint proves and what it does not

It proves that the rows of a sealed window are the ones that were there when a holder of a trusted key sealed it.

It does not prove:

- that an entry was true, or that all events were logged;
- anything about a change made before the window was sealed;
- anything against someone who holds the signing key;
- that the newest checkpoints were not removed, unless you compare with published copies that the attacker could not
  change;
- for a dropped month, more than that it was covered when it was dropped.
