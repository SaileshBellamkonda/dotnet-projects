# SSH audit and session recording sample

A server chains its audit events and records terminal sessions; a client runs one shell session. Afterwards the program:

- checks the stored chain against the head of the trail,
- changes, removes and cuts off stored events and shows what each check reports,
- plays the recording of the session back.

The chain has no key and nothing signs it: keep the head where the writers of the store cannot change it. See
[SSH audit trail](../../../docs/guide/ssh/audit.md) and [session recording](../../../docs/guide/ssh/operations.md#session-recording).

```bash
dotnet run --project samples/Ssh/AuditAndRecording
```

The program ends by itself and exits with 0 when everything held.
