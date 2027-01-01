# SFTP sample

A server serves a temporary folder; a client uploads a file, lists the folder and downloads a file. Path rules of the
access policy keep `published/` read only and `private/` closed, and the client is refused what they deny. See
[SFTP over SSH](../../../docs/guide/ssh/sftp.md).

SFTP is experimental (`GBSSH001`), so the program suppresses that diagnostic where it uses the types.

```bash
dotnet run --project samples/Ssh/Sftp
```

The program ends by itself and exits with 0 when everything held.
