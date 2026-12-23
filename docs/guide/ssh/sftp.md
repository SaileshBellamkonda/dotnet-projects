# SFTP over SSH

SFTP support for the GoldBull SSH libraries is under development. `Ssh.Sftp.Abstractions` holds its contracts: the
client, the file system a server works on, extensions and their settings. The projects for the protocol, the client and
the server are still empty. Nothing implements the contracts yet and no package is published. File transfer is off until
it is enabled, on a client and on a server.

## Experimental status

SFTP is specified by Internet-Drafts only, so every `Ssh.Sftp` assembly is marked experimental as a whole, with the
diagnostic id `GBSSH001`. Code that uses one of their types gets that id as a compile error. To accept that the API can
still change, suppress that id only, in the smallest scope that needs it:

```csharp
#pragma warning disable GBSSH001 // SFTP is experimental.
// Code that uses the SFTP types.
#pragma warning restore GBSSH001
```

## Path rules

An access policy, added with `AddAccessPolicy`, says which paths of the file service a user can use. A path rule of the
policy can name the operations it is for; with none it is for all of them.

`Write` is changing a file that is already there. Making a file, a folder or a link, and renaming something into a
folder, are `Create`. A rule that lists only `Write` therefore covers neither `mkdir` nor a rename into the folder: a
deny rule for `Write` alone leaves them to the other rules, and an allow rule for `Write` alone does not permit them.
List `Create` too, and `Delete` for removing or moving something away.
