# GoldBull.NetTiller.Protocol.Ssh

The SSH transport of NetTiller. It opens the interactive shell of a device with password, private key or
keyboard-interactive authentication, checks the host key against pinned fingerprints, can go through a jump host, and
adds SCP file transfer and exec and port-forwarding channels.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.Ssh
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol(static ssh =>
        ssh.HostKeyFingerprints["core-sw1.example.net"] = "SHA256:<fingerprint of the device>");
```

Host key checking is `SshHostKeyVerificationMode.Strict` by default: a host without a pinned fingerprint is refused.
File transfer (`INetTillerClient.TransferFileAsync`) also needs a driver that supports it, such as the Cisco IOS or Linux
driver.

To bind `SshOptions` from configuration instead, pass a section name:

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true);
```

Other options of `SshOptions` include `JumpHost`, `KeepAliveInterval`, `DefaultPort` and `AllowKeyboardInteractive`.

Private keys are read as PKCS#8 (also encrypted) or unencrypted PKCS#1 or SEC1 PEM, not in the OpenSSH format. The SSH
client offers the algorithms that .NET has primitives for; a device that needs others is served by a package you add with
`UpdateSshClient`. MikroTik RouterOS needs `GoldBull.Ssh.Algorithms.BouncyCastle` for its key exchange
([SSH client and algorithms](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/03-options.html#ssh-client-and-algorithms)).

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A driver package for your devices: `GoldBull.NetTiller.Drivers.<Vendor>` or `GoldBull.NetTiller.Drivers`.

## Documentation

[Options guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/03-options.html)
